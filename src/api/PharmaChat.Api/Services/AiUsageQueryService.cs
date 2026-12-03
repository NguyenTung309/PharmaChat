using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using PharmaChat.Api.Endpoints;
using PharmaChat.Infrastructure.Usage;
using PharmaChat.Infrastructure.Configuration;

namespace PharmaChat.Api.Services;

public sealed class AiUsageQueryService(string connectionString, IUsageBudget budget,
    AiRuntimeConfiguration configuration, TimeProvider? timeProvider = null)
{
    private static readonly string[] Purposes = ["sales_chat", "self_learning", "provider_test", "rag_query", "kb_processing", "embedding_reindex", "legacy"];
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public async Task<AiUsageReportDto> GetReportAsync(Guid tenantId, AiUsageReportQuery query,
        CancellationToken ct = default)
    {
        var (a, items) = await ReadAsync(tenantId, query, true, ct);
        return new(a.Currency, a.Timezone, a.AsOf, a.Summary, a.Series, a.ByPurpose, a.ByModel,
            a.FilterOptions, a.Budget, items, a.Total, query.Page, query.PageSize);
    }

    public async Task<AiUsageAggregates> GetAggregatesAsync(Guid tenantId, AiUsageReportQuery query,
        CancellationToken ct = default) => (await ReadAsync(tenantId, query, false, ct)).Aggregates;

    private async Task<(AiUsageAggregates Aggregates, IReadOnlyList<AiUsageItem> Items)> ReadAsync(
        Guid tenantId, AiUsageReportQuery query, bool history, CancellationToken ct)
    {
        Validate(tenantId, query);
        var asOf = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var rows = new List<UsageRow>();
        var models = new List<AiUsageModelOption>();
        var items = new List<AiUsageItem>();
        await using (var connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await using var command = new SqlCommand("""
                SELECT * INTO #period FROM ai_usage_attempts
                WHERE tenant_id=@tenant AND started_at>=@from AND started_at<@to;
                SELECT * INTO #filtered FROM #period
                WHERE (@provider IS NULL OR provider COLLATE Latin1_General_100_BIN2=@provider)
                  AND (@model IS NULL OR model COLLATE Latin1_General_100_BIN2=@model)
                  AND (@purpose IS NULL OR COALESCE(purpose,'legacy')=@purpose)
                  AND (@kind IS NULL OR kind=@kind) AND (@outcome IS NULL OR outcome=@outcome)
                  AND (@quality IS NULL OR cost_quality=@quality);
                SELECT origin,kind,purpose,provider,model,started_at,dispatch_started_at,completed_at,
                    outcome,cost_quality,calculated_usd,input_tokens,output_tokens FROM #filtered;
                SELECT DISTINCT provider COLLATE Latin1_General_100_BIN2,model COLLATE Latin1_General_100_BIN2
                FROM #period WHERE provider IS NOT NULL AND model IS NOT NULL;
                """ + (history ? HistorySql : ""), connection, transaction);
            command.Parameters.Add("@tenant", SqlDbType.UniqueIdentifier).Value = tenantId;
            command.Parameters.Add("@from", SqlDbType.DateTimeOffset).Value = query.From;
            command.Parameters.Add("@to", SqlDbType.DateTimeOffset).Value = query.To;
            AddFilter(command, "@provider", query.Provider, 128);
            AddFilter(command, "@model", query.Model, 256);
            AddFilter(command, "@purpose", query.Purpose, 32);
            AddFilter(command, "@kind", query.Kind, 16);
            AddFilter(command, "@outcome", query.Outcome, 16);
            AddFilter(command, "@quality", query.CostQuality, 16);
            command.Parameters.Add("@offset", SqlDbType.BigInt).Value = ((long)query.Page - 1) * query.PageSize;
            command.Parameters.Add("@size", SqlDbType.Int).Value = query.PageSize;
            await using (var reader = await command.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                    rows.Add(new(reader.GetString(0), reader.GetString(1), Text(reader, 2), Text(reader, 3), Text(reader, 4),
                        reader.GetDateTimeOffset(5), !reader.IsDBNull(6), !reader.IsDBNull(7), reader.GetString(8), reader.GetString(9),
                        reader.IsDBNull(10) ? null : reader.GetDecimal(10),
                        reader.IsDBNull(11) ? null : reader.GetInt64(11), reader.IsDBNull(12) ? null : reader.GetInt64(12)));
                await reader.NextResultAsync(ct);
                while (await reader.ReadAsync(ct)) models.Add(new(reader.GetString(1), reader.GetString(0), reader.GetString(1)));
                if (history)
                {
                    await reader.NextResultAsync(ct);
                    while (await reader.ReadAsync(ct)) items.Add(ReadItem(reader));
                }
            }
            await transaction.CommitAsync(ct);
        }

        foreach (var profile in configuration.EmbeddingProfiles.Values.Prepend(configuration.Llm))
            if (!string.IsNullOrWhiteSpace(profile.Provider) && !string.IsNullOrWhiteSpace(profile.Model))
                models.Add(new(profile.Model, profile.Provider, profile.Model));
        models = models.Distinct().OrderBy(x => x.Provider, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
        var options = new AiUsageFilterOptions(models.Select(x => x.Provider).Distinct(StringComparer.Ordinal)
            .Select(x => new AiUsageOption(x, x)).ToArray(), models, Purposes.Select(x => new AiUsageOption(x, PurposeLabel(x))).ToArray());
        if (query.Provider is not null && !options.Providers.Any(x => x.Id == query.Provider))
            throw new ArgumentException("Unknown provider in this reporting period.", nameof(query));
        if (query.Model is not null && !models.Any(x => x.Id == query.Model && (query.Provider is null || x.Provider == query.Provider)))
            throw new ArgumentException("Unknown model for the selected provider and reporting period.", nameof(query));
        var month = new DateOnly(asOf.UtcDateTime.Year, asOf.UtcDateTime.Month, 1);
        var currentBudget = await budget.GetMonthAsync(tenantId, month, ct);
        var summary = Summarize(rows);
        var days = rows.GroupBy(x => DateOnly.FromDateTime(x.StartedAt.ToOffset(VietnamOffset).DateTime))
            .ToDictionary(x => x.Key, x => Summarize(x.ToArray()));
        var series = new List<AiUsageDay>();
        var lastDate = DateOnly.FromDateTime(query.To.AddTicks(-1).ToOffset(VietnamOffset).DateTime);
        for (var date = DateOnly.FromDateTime(query.From.ToOffset(VietnamOffset).DateTime);
             ; date = date.AddDays(1))
        {
            var day = days.GetValueOrDefault(date) ?? Summarize([]);
            series.Add(new(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), day.KnownUsd, day.EstimatedUsd, day.LegacyUsd, day.UnknownCostCount));
            if (date == lastDate) break;
        }
        var aggregates = new AiUsageAggregates("USD", "Asia/Ho_Chi_Minh", asOf, summary, series,
            Breakdown(rows, x => x.Origin == "legacy" ? "legacy" : x.Purpose!, PurposeLabel),
            Breakdown(rows, x => x.Origin == "legacy" ? "legacy" : $"{Uri.EscapeDataString(x.Provider!)}/{Uri.EscapeDataString(x.Model!)}",
                Uri.UnescapeDataString), options,
            new("llm", month.ToString("yyyy-MM", CultureInfo.InvariantCulture), Money(currentBudget.SpentUsd), Money(currentBudget.ReservedUsd),
                Money(currentBudget.CapUsd), Money(currentBudget.RemainingUsd)), rows.Count);
        return (aggregates, items);
    }

    private const string HistorySql = """
        WITH page AS (
            SELECT * FROM #filtered ORDER BY started_at DESC,attempt_id DESC OFFSET @offset ROWS FETCH NEXT @size ROWS ONLY
        )
        SELECT a.*,c.id AS authorized_conversation_id,m.id AS authorized_message_id,j.id AS authorized_job_id,
            CASE WHEN k.id IS NOT NULL THEN v.id END AS authorized_kb_version_id,
            g.generation_id AS authorized_generation_id,j.kind AS job_kind
        FROM page a
        LEFT JOIN conversations c ON c.id=a.conversation_id AND c.tenant_id=@tenant AND c.deleted_at IS NULL
        LEFT JOIN messages m ON m.id=a.message_id AND m.tenant_id=@tenant AND m.deleted_at IS NULL
            AND (a.conversation_id IS NULL OR m.conversation_id=c.id)
            AND EXISTS (SELECT 1 FROM conversations mc WHERE mc.id=m.conversation_id AND mc.tenant_id=@tenant AND mc.deleted_at IS NULL)
        LEFT JOIN background_jobs j ON j.id=a.job_id AND j.tenant_id=@tenant
        LEFT JOIN kb_versions v ON v.id=a.kb_version_id AND v.deleted_at IS NULL
        LEFT JOIN kb_modules k ON k.id=v.kb_module_id AND k.tenant_id=@tenant AND k.deleted_at IS NULL
        LEFT JOIN embedding_generations g ON g.generation_id=a.embedding_generation_id AND g.tenant_id=@tenant
        ORDER BY a.started_at DESC,a.attempt_id DESC;
        """;

    private static AiUsageItem ReadItem(SqlDataReader r)
    {
        var conversation = Value<Guid>(r,"authorized_conversation_id");
        var message = Value<Guid>(r,"authorized_message_id");
        var job = Value<Guid>(r,"authorized_job_id");
        var version = Value<Guid>(r,"authorized_kb_version_id");
        var generation = Value<Guid>(r,"authorized_generation_id");
        Guid?[] requested = [Value<Guid>(r,"conversation_id"), Value<Guid>(r,"message_id"), Value<Guid>(r,"job_id"),
            Value<Guid>(r,"kb_version_id"), Value<Guid>(r,"embedding_generation_id")];
        Guid?[] authorized = [conversation,message,job,version,generation];
        var sourceCount = requested.Count(x => x.HasValue);
        var availableCount = authorized.Count(x => x.HasValue);
        var status = sourceCount == 0 ? "none" : availableCount == 0 ? "unavailable" : sourceCount == availableCount ? "available" : "partial";
        var links = new List<AiUsageSourceLink>();
        if (conversation is { } c) links.Add(new("conversation",c,$"/?conversationId={c:D}"));
        if (job is { } j) links.Add(new("job",j,Text(r,r.GetOrdinal("job_kind")) == "embedding_reindex"
            ? $"/settings?tab=embedding&jobId={j:D}" : $"/ai-costs?jobId={j:D}"));
        return new(
        Value<Guid>(r,"attempt_id")!.Value, Value<Guid>(r,"logical_operation_id"), Value<int>(r,"attempt_number"),
        Text(r,r.GetOrdinal("kind"))!, Text(r,r.GetOrdinal("purpose")), Text(r,r.GetOrdinal("origin"))!,
        Text(r,r.GetOrdinal("provider")), Text(r,r.GetOrdinal("model")), Text(r,r.GetOrdinal("runtime_host")),
        Text(r,r.GetOrdinal("config_revision")), Text(r,r.GetOrdinal("pricing_revision")), generation,conversation,message,job,version,
        Text(r,r.GetOrdinal("budget_request_id")), Amount(r,"budget_maximum_usd"),
        Value<DateTimeOffset>(r,"started_at")!.Value, Value<DateTimeOffset>(r,"dispatch_started_at"),
        Value<DateTimeOffset>(r,"completed_at"), Value<DateTimeOffset>(r,"updated_at")!.Value,
        Text(r,r.GetOrdinal("outcome"))!, Text(r,r.GetOrdinal("cost_quality"))!, Value<long>(r,"input_tokens"),
        Value<long>(r,"output_tokens"), Value<long>(r,"cached_input_tokens"), Amount(r,"input_rate_usd",16),
        Amount(r,"output_rate_usd",16), Amount(r,"cached_input_rate_usd",16), Amount(r,"calculated_usd"),
        Text(r,r.GetOrdinal("error_code")), Text(r,r.GetOrdinal("provider_request_id")), Text(r,r.GetOrdinal("legacy_request_id")),
        Value<bool>(r,"legacy_is_estimated"), status, links);
    }

    private static T? Value<T>(SqlDataReader reader, string name) where T : struct =>
        reader.IsDBNull(reader.GetOrdinal(name)) ? null : reader.GetFieldValue<T>(reader.GetOrdinal(name));
    private static string? Amount(SqlDataReader reader, string name, int scale = 12) =>
        Value<decimal>(reader,name)?.ToString("F" + scale, CultureInfo.InvariantCulture);

    private static void Validate(Guid tenantId, AiUsageReportQuery query)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant is required.", nameof(tenantId));
        ArgumentNullException.ThrowIfNull(query);
        if (query.From == default || query.To == default || query.From.Offset != TimeSpan.Zero || query.To.Offset != TimeSpan.Zero
            || query.To <= query.From || query.To - query.From > TimeSpan.FromDays(366))
            throw new ArgumentException("A UTC [from,to) period of at most 366 days is required.", nameof(query));
        if (query.Page < 1 || query.PageSize is < 1 or > 100)
            throw new ArgumentException("Page must be positive and pageSize must be between 1 and 100.", nameof(query));
        if (query.To.AddTicks(-1) > DateTimeOffset.MaxValue.AddHours(-7))
            throw new ArgumentException("The reporting period must fit the Vietnam calendar.", nameof(query));
        ValidateId(query.Provider, 128);
        ValidateId(query.Model, 256);
        ValidateEnum(query.Purpose, Purposes);
        ValidateEnum(query.Kind, ["llm", "embedding"]);
        ValidateEnum(query.Outcome, ["started", "succeeded", "failed", "unknown"]);
        ValidateEnum(query.CostQuality, ["pending", "usage_priced", "estimated", "unknown", "legacy"]);
    }

    private static void ValidateId(string? value, int maximumLength)
    {
        if (value is not null && (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength
            || value != value.Trim() || value.Any(char.IsControl)))
            throw new ArgumentException("Provider/model must be an unpadded identifier within the ledger length limit.");
    }

    private static void ValidateEnum(string? value, string[] allowed)
    {
        if (value is not null && !allowed.Contains(value, StringComparer.Ordinal))
            throw new ArgumentException("Unknown report filter value.");
    }

    private static AiUsageSummary Summarize(IReadOnlyList<UsageRow> rows)
    {
        var calls = rows.Where(x => x.Origin == "runtime" && x.Dispatched).ToArray();
        var priced = calls.Where(x => x.Cost.HasValue && x.Quality is "usage_priced" or "estimated").ToArray();
        var known = priced.Where(x => x.Quality == "usage_priced").Sum(x => x.Cost!.Value);
        var estimated = priced.Where(x => x.Quality == "estimated").Sum(x => x.Cost!.Value);
        var legacy = rows.Where(x => x.Origin == "legacy").ToArray();
        var legacyCost = legacy.Sum(x => x.Cost ?? 0m);
        return new(Money(known), Money(estimated), Money(legacyCost), Money(known + estimated + legacyCost),
            calls.Length, priced.Length, calls.Count(x => x.Completed && x.Outcome is "failed" or "unknown" && x.Cost is null),
            calls.Count(x => !x.Completed), legacy.Length, legacy.Count(x => x.Cost is null),
            calls.Sum(x => x.Input ?? 0), calls.Sum(x => x.Output ?? 0),
            calls.Count(x => x.Input is null || x.Kind == "llm" && x.Output is null),
            priced.Length == 0 ? null : Money((known + estimated) / priced.Length));
    }

    private static AiUsageBreakdown[] Breakdown(IReadOnlyList<UsageRow> rows, Func<UsageRow, string> key,
        Func<string, string>? label = null) => rows
        .GroupBy(key).OrderBy(x => x.Key, StringComparer.Ordinal).Select(group =>
        {
            var sum = Summarize(group.ToArray());
            return new AiUsageBreakdown(group.Key, label?.Invoke(group.Key) ?? group.Key, sum.KnownUsd, sum.EstimatedUsd, sum.LegacyUsd, sum.ExternalCallCount, sum.UnknownCostCount);
        }).ToArray();

    private static string Money(decimal value) => value.ToString("F12", CultureInfo.InvariantCulture);
    private static string PurposeLabel(string purpose) => purpose switch
    {
        "sales_chat" => "Tư vấn bán hàng", "self_learning" => "Đánh giá hội thoại / đề xuất tri thức",
        "provider_test" => "Kiểm tra cấu hình", "rag_query" => "Embedding tìm kiếm",
        "kb_processing" => "Xử lý / phát hành / khôi phục tài liệu", "embedding_reindex" => "Tạo lại vector",
        "legacy" => "Dữ liệu cũ", _ => purpose
    };
    private static string? Text(SqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    private static void AddFilter(SqlCommand command, string name, string? value, int size) =>
        command.Parameters.Add(name, SqlDbType.NVarChar, size).Value = (object?)value ?? DBNull.Value;

    private sealed record UsageRow(string Origin, string Kind, string? Purpose, string? Provider, string? Model,
        DateTimeOffset StartedAt, bool Dispatched, bool Completed, string Outcome, string Quality, decimal? Cost, long? Input, long? Output);
}
