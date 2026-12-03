using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Services.Orders;

public sealed class OrderQueryService(AppDbContext db, TimeProvider? timeProvider = null)
{
    public OrdersQuery? Parse(IQueryCollection values)
    {
        var q = values["q"].ToString().Trim();
        var status = values["status"].ToString();
        if (q.Length > 200 || status is not ("" or "awaiting_payment" or "customer_reported_paid")) return null;
        if (!ReadPositive("page", 1, out var page) || !ReadPositive("pageSize", 25, out var size) || size is not (10 or 25 or 50 or 100)) return null;
        var today = DateOnly.FromDateTime((timeProvider ?? TimeProvider.System).GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);
        var from = new DateTimeOffset(today.AddDays(-29).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
        var to = new DateTimeOffset(today.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
        if (values.ContainsKey("from") || values.ContainsKey("to"))
        {
            if (!ReadDate("from", out from) || !ReadDate("to", out to) || from >= to) return null;
        }
        return new(q.Length == 0 ? null : q, status.Length == 0 ? null : status, from, to, page, size);

        bool ReadPositive(string key, int fallback, out int value)
        {
            value = fallback;
            return !values.ContainsKey(key) || (int.TryParse(values[key], NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0);
        }
        bool ReadDate(string key, out DateTimeOffset value)
        {
            var raw = values[key].ToString();
            value = default;
            return raw.Contains('T') && (raw.EndsWith('Z') || raw.LastIndexOf('+') > 10 || raw.LastIndexOf('-') > 10)
                && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
        }
    }

    public async Task<OrdersResponse> GetAsync(OrdersQuery query, CancellationToken ct = default)
    {
        if (db.ModelTenantId == Guid.Empty) throw new InvalidOperationException("Tenant is required.");
        if (query.From >= query.To || query.Page < 1 || query.PageSize is not (10 or 25 or 50 or 100)
            || query.Q?.Length > 200 || query.Status is not (null or "awaiting_payment" or "customer_reported_paid"))
            throw new ArgumentException("Invalid orders query.", nameof(query));
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            SET NOCOUNT ON;
            SELECT id,conversation_id,code,created_at,total_vnd,payment_status,
                COALESCE(JSON_VALUE(snapshot_json,'$.RecipientName'),N'') recipient_name,
                COALESCE(JSON_VALUE(snapshot_json,'$.Phone'),N'') phone
            INTO #cohort FROM orders
            WHERE tenant_id=@tenant AND created_at>=@from AND created_at<@to
              AND (@q IS NULL OR code COLLATE Latin1_General_100_CI_AS LIKE @q ESCAPE '~'
                OR JSON_VALUE(snapshot_json,'$.RecipientName') COLLATE Latin1_General_100_CI_AS LIKE @q ESCAPE '~'
                OR JSON_VALUE(snapshot_json,'$.Phone') LIKE @q ESCAPE '~');
            SELECT COUNT_BIG(*),
                COALESCE(SUM(CONVERT(bigint,CASE WHEN payment_status='awaiting_payment' THEN 1 ELSE 0 END)),0),
                COALESCE(SUM(CONVERT(bigint,CASE WHEN payment_status='customer_reported_paid' THEN 1 ELSE 0 END)),0),
                CONVERT(varchar(40),COALESCE(SUM(CASE WHEN payment_status='customer_reported_paid' THEN CONVERT(decimal(38,0),total_vnd) ELSE 0 END),0))
            FROM #cohort;
            SELECT * INTO #filtered FROM #cohort WHERE @status IS NULL OR payment_status=@status;
            DECLARE @total bigint=(SELECT COUNT_BIG(*) FROM #filtered);
            DECLARE @last bigint=CASE WHEN @total=0 THEN 1 ELSE (@total-1)/@size+1 END;
            DECLARE @effective int=CASE WHEN @page>@last THEN @last ELSE @page END;
            SELECT @total,@effective;
            SELECT * INTO #page FROM #filtered ORDER BY created_at DESC,id DESC
                OFFSET (CONVERT(bigint,@effective)-1)*@size ROWS FETCH NEXT @size ROWS ONLY;
            SELECT p.*,c.item_count,JSON_VALUE(i.snapshot_json,'$.Name'),
                TRY_CONVERT(int,JSON_VALUE(i.snapshot_json,'$.Quantity')),JSON_VALUE(i.snapshot_json,'$.Unit')
            FROM #page p
            CROSS APPLY (SELECT COUNT_BIG(*) item_count FROM order_items WHERE tenant_id=@tenant AND order_id=p.id) c
            OUTER APPLY (SELECT TOP(1) snapshot_json FROM order_items WHERE tenant_id=@tenant AND order_id=p.id
                ORDER BY JSON_VALUE(snapshot_json,'$.NormalizedCode'),JSON_VALUE(snapshot_json,'$.ProductCode'),id) i
            ORDER BY p.created_at DESC,p.id DESC;
            """, connection);
        command.Parameters.Add("@tenant", SqlDbType.UniqueIdentifier).Value = db.ModelTenantId;
        command.Parameters.Add("@from", SqlDbType.DateTimeOffset).Value = query.From;
        command.Parameters.Add("@to", SqlDbType.DateTimeOffset).Value = query.To;
        command.Parameters.Add("@status", SqlDbType.VarChar, 32).Value = (object?)query.Status ?? DBNull.Value;
        var search = query.Q?.Replace("~", "~~").Replace("%", "~%").Replace("_", "~_").Replace("[", "~[");
        command.Parameters.Add("@q", SqlDbType.NVarChar, 402).Value = search is null ? DBNull.Value : $"%{search}%";
        command.Parameters.Add("@page", SqlDbType.Int).Value = query.Page;
        command.Parameters.Add("@size", SqlDbType.Int).Value = query.PageSize;
        await using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        var summary = new OrdersSummary(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetString(3));
        await reader.NextResultAsync(ct); await reader.ReadAsync(ct);
        var total = reader.GetInt64(0); var page = reader.GetInt32(1);
        await reader.NextResultAsync(ct);
        var items = new List<OrderListItem>();
        while (await reader.ReadAsync(ct))
            items.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetDateTimeOffset(3),
                reader.GetString(6), reader.GetString(7), reader.GetInt64(4).ToString(CultureInfo.InvariantCulture), reader.GetString(5),
                reader.GetInt64(8), reader.IsDBNull(9) ? null : new(reader.GetString(9), reader.GetInt32(10), reader.GetString(11))));
        return new(items, total, page, query.PageSize, query.From, query.To, summary);
    }
}
