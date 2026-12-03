using Microsoft.Data.SqlClient;
using PharmaChat.Domain.Agents;

namespace PharmaChat.Infrastructure.Usage;

public sealed class SqlUsageBudget(string connectionString, decimal monthlyCapUsd = 200m,
    IReadOnlyDictionary<string, decimal>? tenantCaps = null) : IUsageBudget
{
    public async Task ReconcileCurrentMonthAsync(DateOnly monthUtc, CancellationToken ct = default)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { await ReconcileMonthAsync(monthUtc, ct); return; }
            catch (SqlException ex) when (attempt < 30 && ex.Number is 208 or 4060)
            {
                // On a fresh deployment the API may still be creating the shared schema.
                using var pool = new SqlConnection(connectionString);
                SqlConnection.ClearPool(pool);
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
        }
    }

    private async Task ReconcileMonthAsync(DateOnly monthUtc, CancellationToken ct)
    {
        monthUtc = new(monthUtc.Year, monthUtc.Month, 1);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        var tenants = new List<Guid>();
        await using (var query = Command(connection, null,
            "SELECT tenant_id FROM llm_monthly_budgets WHERE month_utc=@month ORDER BY tenant_id",
            ("@month", monthUtc.ToDateTime(TimeOnly.MinValue))))
        await using (var reader = await query.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) tenants.Add(reader.GetGuid(0));
        foreach (var tenant in tenants)
        {
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await LockTenantAsync(connection, transaction, tenant, ct);
            await using var update = Command(connection, transaction,
                "UPDATE llm_monthly_budgets SET cap_usd=@cap WHERE tenant_id=@tenant AND month_utc=@month",
                ("@cap", Cap(tenant)), ("@tenant", tenant), ("@month", monthUtc.ToDateTime(TimeOnly.MinValue)));
            await update.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
        }
    }

    private decimal Cap(Guid tenantId)
    {
        var cap = tenantCaps is not null && tenantCaps.TryGetValue(tenantId.ToString(), out var tenantCap) ? tenantCap : monthlyCapUsd;
        ValidateAmount(cap);
        return cap;
    }

    public async Task<bool> TryReserveAsync(Guid tenantId, string requestId, DateOnly monthUtc, decimal maximumUsd, CancellationToken ct = default)
    {
        ValidateKey(tenantId, requestId);
        ValidateAmount(maximumUsd);
        if (maximumUsd == 0) throw new ArgumentOutOfRangeException(nameof(maximumUsd));
        monthUtc = new(monthUtc.Year, monthUtc.Month, 1);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await LockTenantAsync(connection, transaction, tenantId, ct);
        var accepted = await TryReserveAsync(connection, transaction, tenantId, requestId, monthUtc, maximumUsd, ct);
        await transaction.CommitAsync(ct);
        return accepted;
    }

    internal async Task<bool> TryReserveAsync(SqlConnection connection, SqlTransaction transaction, Guid tenantId,
        string requestId, DateOnly monthUtc, decimal maximumUsd, CancellationToken ct)
    {
        monthUtc = new(monthUtc.Year, monthUtc.Month, 1);
        ValidateKey(tenantId, requestId);
        ValidateAmount(maximumUsd);
        if (maximumUsd == 0) throw new ArgumentOutOfRangeException(nameof(maximumUsd));
        var previous = await ReadReservationAsync(connection, transaction, tenantId, requestId, ct);
        if (previous is not null)
        {
            if (previous.MonthUtc != monthUtc || previous.MaximumUsd != maximumUsd)
                throw new InvalidOperationException("Reservation key was already used with different inputs.");
            return previous.Status != "rejected";
        }
        await using var command = Command(connection, transaction, """
            IF NOT EXISTS (SELECT 1 FROM llm_monthly_budgets WHERE tenant_id=@tenant AND month_utc=@month)
                INSERT INTO llm_monthly_budgets(tenant_id,month_utc,cap_usd) VALUES(@tenant,@month,@cap);
            UPDATE llm_monthly_budgets SET cap_usd=@cap WHERE tenant_id=@tenant AND month_utc=@month;
            UPDATE llm_monthly_budgets WITH (UPDLOCK,ROWLOCK)
                SET reserved_usd=reserved_usd+@maximum
                WHERE tenant_id=@tenant AND month_utc=@month AND spent_usd+reserved_usd+@maximum<=cap_usd;
            DECLARE @accepted BIT = CASE WHEN @@ROWCOUNT=1 THEN 1 ELSE 0 END;
            INSERT INTO llm_budget_reservations(tenant_id,request_id,month_utc,maximum_usd,status)
                VALUES(@tenant,@request,@month,@maximum,CASE WHEN @accepted=1 THEN 'held' ELSE 'rejected' END);
            SELECT @accepted;
            """, ("@tenant", tenantId), ("@request", requestId), ("@month", monthUtc.ToDateTime(TimeOnly.MinValue)),
            ("@maximum", maximumUsd), ("@cap", Cap(tenantId)));
        var accepted = (bool)(await command.ExecuteScalarAsync(ct))!;
        return accepted;
    }

    public async Task SettleAsync(Guid tenantId, string requestId, decimal actualUsd, bool estimated, CancellationToken ct = default)
    {
        ValidateKey(tenantId, requestId);
        ValidateAmount(actualUsd);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await LockTenantAsync(connection, transaction, tenantId, ct);
        await SettleAsync(connection, transaction, tenantId, requestId, actualUsd, estimated, ct);
        await transaction.CommitAsync(ct);
    }

    internal static async Task SettleAsync(SqlConnection connection, SqlTransaction transaction, Guid tenantId,
        string requestId, decimal actualUsd, bool estimated, CancellationToken ct)
    {
        ValidateKey(tenantId, requestId);
        ValidateAmount(actualUsd);
        var reservation = await ReadReservationAsync(connection, transaction, tenantId, requestId, ct)
            ?? throw new InvalidOperationException("Reservation does not exist.");
        if (reservation.Status == "rejected") throw new InvalidOperationException("Reservation was rejected.");
        if (reservation.Status == "settled") return;
        // Missing usage cannot release funds based on an optimistic estimate.
        var usage = new LlmUsageRecord(actualUsd, estimated ? Math.Max(actualUsd, reservation.MaximumUsd) : actualUsd, estimated);
        await using var command = Command(connection, transaction, """
            UPDATE llm_monthly_budgets SET reserved_usd=reserved_usd-@maximum, spent_usd=spent_usd+@charged
                WHERE tenant_id=@tenant AND month_utc=@month;
            INSERT INTO llm_usage_records(tenant_id,request_id,reported_usd,charged_usd,is_estimated)
                VALUES(@tenant,@request,@reported,@charged,@estimated);
            UPDATE llm_budget_reservations SET status='settled' WHERE tenant_id=@tenant AND request_id=@request;
            """, ("@tenant", tenantId), ("@request", requestId), ("@month", reservation.MonthUtc.ToDateTime(TimeOnly.MinValue)),
            ("@maximum", reservation.MaximumUsd), ("@reported", usage.ReportedUsd), ("@charged", usage.ChargedUsd), ("@estimated", usage.IsEstimated));
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<UsageMonth> GetMonthAsync(Guid tenantId, DateOnly monthUtc, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant is required.", nameof(tenantId));
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = Command(connection, null,
            "SELECT spent_usd,reserved_usd,cap_usd FROM llm_monthly_budgets WHERE tenant_id=@tenant AND month_utc=@month",
            ("@tenant", tenantId), ("@month", new DateTime(monthUtc.Year, monthUtc.Month, 1)));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetDecimal(0), reader.GetDecimal(1), reader.GetDecimal(2)) : new(0, 0, Cap(tenantId));
    }

    internal static async Task LockTenantAsync(SqlConnection connection, SqlTransaction transaction, Guid tenantId, CancellationToken ct)
    {
        // Serialize mutations for one tenant, including creation of its first monthly row.
        await using var command = Command(connection, transaction, """
            DECLARE @result INT;
            EXEC @result=sys.sp_getapplock @Resource=@resource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
            IF @result<0 THROW 51001,'Unable to acquire usage budget lock.',1;
            """, ("@resource", "llm-budget:" + tenantId));
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<LlmBudgetReservation?> ReadReservationAsync(SqlConnection connection, SqlTransaction transaction,
        Guid tenant, string request, CancellationToken ct)
    {
        await using var command = Command(connection, transaction,
            "SELECT month_utc,maximum_usd,status FROM llm_budget_reservations WHERE tenant_id=@tenant AND request_id=@request",
            ("@tenant", tenant), ("@request", request));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(DateOnly.FromDateTime(reader.GetDateTime(0)), reader.GetDecimal(1), reader.GetString(2)) : null;
    }

    private static SqlCommand Command(SqlConnection connection, SqlTransaction? transaction, string sql, params (string Name, object Value)[] parameters)
    {
        var command = new SqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }

    private static void ValidateKey(Guid tenantId, string requestId)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 128) throw new ArgumentException("Request ID must have 1–128 characters.", nameof(requestId));
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount < 0 || amount > 1_000_000_000m || decimal.Round(amount, 8) != amount)
            throw new ArgumentOutOfRangeException(nameof(amount));
    }
}
