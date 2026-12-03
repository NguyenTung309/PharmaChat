using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PharmaChat.Infrastructure.Usage;

public sealed class SqlAiUsageRecorder(string connectionString, SqlUsageBudget budget,
    ILogger<SqlAiUsageRecorder>? logger = null, decimal alertThreshold = .8m) : IAiUsageRecorder
{
    public async Task<bool> TryBeginAsync(AiUsageStart start, CancellationToken ct = default)
    {
        ValidateStart(start);
        start = start with { StartedAt = start.StartedAt?.ToUniversalTime() };
        var hash = Hash(start);
        var tenant = start.Context.TenantId;
        var at = start.StartedAt ?? DateTimeOffset.UtcNow;
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await SqlUsageBudget.LockTenantAsync(connection, transaction, tenant, ct);
        await using (var existing = Command(connection, transaction,
            "SELECT start_hash FROM ai_usage_attempts WHERE tenant_id=@tenant AND attempt_id=@attempt",
            ("@tenant", tenant), ("@attempt", start.AttemptId)))
        {
            if (await existing.ExecuteScalarAsync(ct) is byte[] previous)
            {
                if (!previous.SequenceEqual(hash)) throw Conflict(tenant, start.AttemptId);
                return true;
            }
        }
        await ValidateOwnersAsync(connection, transaction, start, ct);
        if (start.BudgetRequestId is { } request)
        {
            await using var used = Command(connection, transaction,
                "SELECT COUNT(*) FROM llm_budget_reservations WHERE tenant_id=@tenant AND request_id=@request",
                ("@tenant", tenant), ("@request", request));
            if ((int)(await used.ExecuteScalarAsync(ct))! != 0) throw Conflict(tenant, start.AttemptId);
            if (!await budget.TryReserveAsync(connection, transaction, tenant, request,
                DateOnly.FromDateTime(at.UtcDateTime), start.BudgetMaximumUsd!.Value, ct)) return false;
        }
        await using var insert = Command(connection, transaction, """
            INSERT INTO ai_usage_attempts(tenant_id,attempt_id,logical_operation_id,attempt_number,kind,purpose,origin,
                provider,model,runtime_host,config_revision,pricing_revision,embedding_generation_id,
                conversation_id,message_id,job_id,kb_version_id,budget_request_id,budget_maximum_usd,
                started_at,updated_at,outcome,cost_quality,input_rate_usd,output_rate_usd,cached_input_rate_usd,start_hash)
            VALUES(@tenant,@attempt,@logical,@number,@kind,@purpose,'runtime',@provider,@model,@host,@config,@pricing,@generation,
                @conversation,@message,@job,@version,@request,@maximum,@at,@at,'started','pending',@input,@output,@cached,@hash)
            """, ("@tenant", tenant), ("@attempt", start.AttemptId), ("@logical", start.Context.LogicalOperationId),
            ("@number", start.AttemptNumber), ("@kind", start.Kind), ("@purpose", start.Context.Purpose),
            ("@provider", start.Provider), ("@model", start.Model), ("@host", start.RuntimeHost),
            ("@config", start.ConfigRevision), ("@pricing", start.PricingRevision), ("@generation", start.EmbeddingGenerationId),
            ("@conversation", start.Context.ConversationId), ("@message", start.Context.MessageId), ("@job", start.Context.JobId),
            ("@version", start.Context.KbVersionId), ("@request", start.BudgetRequestId), ("@maximum", start.BudgetMaximumUsd),
            ("@at", at), ("@input", start.InputRateUsd), ("@output", start.OutputRateUsd),
            ("@cached", start.CachedInputRateUsd), ("@hash", hash));
        await insert.ExecuteNonQueryAsync(ct);
        await InsertEventAsync(connection, transaction, tenant, start.AttemptId, ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task MarkDispatchAsync(Guid tenantId, Guid attemptId, CancellationToken ct = default)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        // Pessimistic in-flight state survives a crash without claiming a zero-cost call.
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var command = Command(connection, transaction, """
            UPDATE ai_usage_attempts SET dispatch_started_at=SYSUTCDATETIME(),updated_at=SYSUTCDATETIME(),
                outcome='unknown',cost_quality='unknown'
            WHERE tenant_id=@tenant AND attempt_id=@attempt AND dispatch_started_at IS NULL AND completed_at IS NULL;
            """, ("@tenant", tenantId), ("@attempt", attemptId));
        if (await command.ExecuteNonQueryAsync(ct) != 1) throw Conflict(tenantId, attemptId);
        await InsertEventAsync(connection, transaction, tenantId, attemptId, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task CompleteAsync(Guid tenantId, Guid attemptId, AiUsageCompletion completion, CancellationToken ct = default)
    {
        completion = completion with { ProviderRequestId = SafeRequestId(completion.ProviderRequestId) };
        ValidateCompletion(completion);
        var hash = Hash(completion);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await SqlUsageBudget.LockTenantAsync(connection, transaction, tenantId, ct);
        string? request;
        bool dispatched;
        decimal? inputRate, outputRate, cachedRate;
        await using (var query = Command(connection, transaction, """
            SELECT completion_hash,budget_request_id,dispatch_started_at,input_rate_usd,output_rate_usd,cached_input_rate_usd,kind
            FROM ai_usage_attempts WITH (UPDLOCK) WHERE tenant_id=@tenant AND attempt_id=@attempt AND origin='runtime'
            """, ("@tenant", tenantId), ("@attempt", attemptId)))
        await using (var reader = await query.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) throw Conflict(tenantId, attemptId);
            if (!reader.IsDBNull(0))
            {
                if (!((byte[])reader[0]).SequenceEqual(hash)) throw Conflict(tenantId, attemptId);
                return;
            }
            request = reader.IsDBNull(1) ? null : reader.GetString(1);
            dispatched = !reader.IsDBNull(2);
            inputRate = reader.IsDBNull(3) ? null : reader.GetDecimal(3);
            outputRate = reader.GetString(6) == "embedding" ? 0 : reader.IsDBNull(4) ? null : reader.GetDecimal(4);
            cachedRate = reader.IsDBNull(5) ? null : reader.GetDecimal(5);
        }
        if (dispatched && completion.ErrorCode == "preflight_cancelled") throw Conflict(tenantId, attemptId);
        if (!dispatched && (completion.Outcome != "failed" || completion.ErrorCode != "preflight_cancelled"
            || completion.CostQuality != "usage_priced" || completion.CalculatedUsd != 0
            || completion.InputTokens != 0 || completion.OutputTokens != 0)) throw Conflict(tenantId, attemptId);
        if (completion.CalculatedUsd is { } amount)
        {
            if (inputRate is null || outputRate is null || completion.InputTokens is null || completion.OutputTokens is null
                || AiUsagePricing.Calculate(completion.InputTokens.Value, completion.OutputTokens.Value,
                    inputRate.Value, outputRate.Value, completion.CachedInputTokens ?? 0, cachedRate) != amount)
                throw new ArgumentException("Usage cost does not match the stored pricing snapshot.");
            if (request is not null)
                await SqlUsageBudget.SettleAsync(connection, transaction, tenantId, request,
                    ToBudget(amount), completion.CostQuality == "estimated", ct);
        }
        await using var update = Command(connection, transaction, """
            UPDATE ai_usage_attempts SET outcome=@outcome,cost_quality=@quality,input_tokens=@input,output_tokens=@output,
                cached_input_tokens=@cached,calculated_usd=@cost,error_code=@error,provider_request_id=@providerRequest,
                completed_at=SYSUTCDATETIME(),updated_at=SYSUTCDATETIME(),completion_hash=@hash
            WHERE tenant_id=@tenant AND attempt_id=@attempt
            """, ("@outcome", completion.Outcome), ("@quality", completion.CostQuality), ("@input", completion.InputTokens),
            ("@output", completion.OutputTokens), ("@cached", completion.CachedInputTokens), ("@cost", completion.CalculatedUsd),
            ("@error", completion.ErrorCode), ("@providerRequest", completion.ProviderRequestId),
            ("@hash", hash), ("@tenant", tenantId), ("@attempt", attemptId));
        await update.ExecuteNonQueryAsync(ct);
        await InsertEventAsync(connection, transaction, tenantId, attemptId, ct);
        UsageMonth? month = null;
        if (request is not null)
        {
            await using var balance = Command(connection, transaction, """
                SELECT b.spent_usd,b.reserved_usd,b.cap_usd FROM llm_monthly_budgets b
                JOIN llm_budget_reservations r ON r.tenant_id=b.tenant_id AND r.month_utc=b.month_utc
                WHERE r.tenant_id=@tenant AND r.request_id=@request
                """, ("@tenant", tenantId), ("@request", request));
            await using var reader = await balance.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct)) month = new(reader.GetDecimal(0), reader.GetDecimal(1), reader.GetDecimal(2));
        }
        await transaction.CommitAsync(ct);
        if (month is not null && month.SpentUsd + month.ReservedUsd >= month.CapUsd * alertThreshold)
            (logger ?? NullLogger<SqlAiUsageRecorder>.Instance).LogWarning(
                "LLM budget alert for tenant {TenantId}: spent={Spent}, reserved={Reserved}, cap={Cap}",
                tenantId, month.SpentUsd, month.ReservedUsd, month.CapUsd);
    }

    private static async Task ValidateOwnersAsync(SqlConnection connection, SqlTransaction transaction, AiUsageStart start, CancellationToken ct)
    {
        await using var command = Command(connection, transaction, """
            IF (@conversation IS NOT NULL AND NOT EXISTS(SELECT 1 FROM conversations WHERE id=@conversation AND tenant_id=@tenant AND deleted_at IS NULL))
                OR (@message IS NOT NULL AND NOT EXISTS(SELECT 1 FROM messages WHERE id=@message AND tenant_id=@tenant AND (@conversation IS NULL OR conversation_id=@conversation)))
                OR (@job IS NOT NULL AND NOT EXISTS(SELECT 1 FROM background_jobs WHERE id=@job AND tenant_id=@tenant))
                OR (@version IS NOT NULL AND NOT EXISTS(SELECT 1 FROM kb_versions v JOIN kb_modules m ON m.id=v.kb_module_id WHERE v.id=@version AND m.tenant_id=@tenant))
                THROW 51002,'AI usage source is not available for this tenant.',1;
            """, ("@tenant", start.Context.TenantId), ("@conversation", start.Context.ConversationId),
            ("@message", start.Context.MessageId), ("@job", start.Context.JobId), ("@version", start.Context.KbVersionId));
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void ValidateStart(AiUsageStart start)
    {
        if (start.Context.TenantId == Guid.Empty || start.Context.LogicalOperationId == Guid.Empty || start.AttemptId == Guid.Empty
            || start.AttemptNumber < 1 || start.Kind is not ("llm" or "embedding") || start.RuntimeHost is not ("api" or "agent")
            || start.Context.Purpose is not ("sales_chat" or "self_learning" or "provider_test" or "rag_query" or "kb_processing" or "embedding_reindex")
            || !SafeLabel(start.Provider, 128) || !SafeLabel(start.Model, 256)
            || !Regex.IsMatch(start.ConfigRevision, "^[a-f0-9]{64}$") || !Regex.IsMatch(start.PricingRevision, "^[a-f0-9]{64}$")
            || !ValidRate(start.InputRateUsd) || !ValidRate(start.OutputRateUsd) || !ValidRate(start.CachedInputRateUsd))
            throw new ArgumentException("Invalid AI usage metadata.");
        if (start.Kind == "llm" && (start.BudgetRequestId is null || start.BudgetMaximumUsd is null
            || start.InputRateUsd is null || start.OutputRateUsd is null)) throw new ArgumentException("LLM reservation and prices are required.");
        if ((start.BudgetRequestId is null) != (start.BudgetMaximumUsd is null)
            || start.BudgetRequestId is { Length: > 128 } || start.BudgetRequestId is not null && string.IsNullOrWhiteSpace(start.BudgetRequestId)
            || start.BudgetMaximumUsd is { } maximum && (maximum <= 0 || maximum > 1_000_000_000m || decimal.Round(maximum, 8) != maximum))
            throw new ArgumentException("Invalid AI usage reservation.");
    }

    private static void ValidateCompletion(AiUsageCompletion completion)
    {
        if (completion.Outcome is not ("succeeded" or "failed" or "unknown")
            || completion.CostQuality is not ("usage_priced" or "estimated" or "unknown")
            || completion.InputTokens < 0 || completion.OutputTokens < 0 || completion.CachedInputTokens < 0
            || completion.CachedInputTokens is not null && (completion.InputTokens is null || completion.CachedInputTokens > completion.InputTokens)
            || completion.CalculatedUsd < 0 || completion.CalculatedUsd is { } amount && decimal.Round(amount, 12) != amount
            || (completion.CostQuality == "unknown") != (completion.CalculatedUsd is null)
            || completion.ErrorCode is not (null or "preflight_cancelled" or "provider_error" or "provider_timeout" or "provider_cancelled" or "usage_missing" or "usage_invalid"))
            throw new ArgumentException("Invalid AI usage completion metadata.");
    }

    private AiUsageConflictException Conflict(Guid tenant, Guid attempt)
    {
        (logger ?? NullLogger<SqlAiUsageRecorder>.Instance).LogWarning("AI usage conflict for tenant {TenantId}, attempt {AttemptId}", tenant, attempt);
        return new();
    }

    private static bool ValidRate(decimal? rate) => rate is null || rate >= 0 && rate <= 1_000_000m && decimal.Round(rate.Value, 16) == rate;
    private static async Task InsertEventAsync(SqlConnection connection, SqlTransaction transaction, Guid tenantId, Guid attemptId, CancellationToken ct)
    {
        await using var command = Command(connection, transaction, """
            INSERT INTO ai_usage_events(event_id,tenant_id,attempt_id,created_at)
            VALUES(@event,@tenant,@attempt,SYSUTCDATETIME())
            """, ("@event", Guid.NewGuid()), ("@tenant", tenantId), ("@attempt", attemptId));
        await command.ExecuteNonQueryAsync(ct);
    }

    private static bool SafeLabel(string value, int maximum) => value.Length <= maximum && Regex.IsMatch(value, "^[A-Za-z0-9._:/-]+$");
    private static string? SafeRequestId(string? value) => value is not null && value.Length <= 128 && Regex.IsMatch(value, "^[A-Za-z0-9._:-]+$") ? value : null;
    private static decimal ToBudget(decimal amount) => decimal.Ceiling(amount * 100_000_000m) / 100_000_000m;
    private static byte[] Hash<T>(T value) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value));
    private static SqlCommand Command(SqlConnection connection, SqlTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = new SqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            var parameter = command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            if (value is decimal) { parameter.SqlDbType = System.Data.SqlDbType.Decimal; parameter.Precision = 28; parameter.Scale = name == "@maximum" ? (byte)8 : name == "@cost" ? (byte)12 : (byte)16; }
        }
        return command;
    }
}
