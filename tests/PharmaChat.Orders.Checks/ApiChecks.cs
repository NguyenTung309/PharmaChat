using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

internal static partial class OrdersChecks
{
    private static async Task ApiChecks(HttpClient client)
    {
        using var first = await Get(client, "?q=Kh%C3%A1ch&pageSize=10"); var root = first.RootElement;
        Check(root.GetProperty("total").GetInt64() == 31 && root.GetProperty("items").GetArrayLength() == 10, "Default30VN days and page size10 from SQL");
        var vnToday = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Date;
        Check(root.GetProperty("from").GetDateTimeOffset() == new DateTimeOffset(vnToday.AddDays(-29), TimeSpan.FromHours(7))
            && root.GetProperty("to").GetDateTimeOffset() == new DateTimeOffset(vnToday.AddDays(1), TimeSpan.FromHours(7)), "Actual API default is exactly30inclusive VN dates");
        Check(root.GetProperty("summary").GetProperty("totalOrders").GetInt64() == 31, "One order with3items counts once");
        Check(root.GetProperty("summary").GetProperty("customerReportedPaidValueVnd").GetString() == "3200000", "Paid value aggregated once per order");
        using var second = await Get(client, "?q=Kh%C3%A1ch&pageSize=10&page=2");
        Check(root.GetProperty("summary").ToString() == second.RootElement.GetProperty("summary").ToString(), "Page2 does not change cards");
        Check(!root.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Intersect(second.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())).Any(), "Stable pages do not overlap tied timestamps");
        using var paid = await Get(client, "?q=Kh%C3%A1ch&status=customer_reported_paid");
        Check(paid.RootElement.GetProperty("total").GetInt64() == 10 && paid.RootElement.GetProperty("summary").GetProperty("totalOrders").GetInt64() == 31, "Status filters table but not cohort cards");
        using var phone = await Get(client, "?q=0900123456");
        var unique = phone.RootElement.GetProperty("items")[0]; var code = unique.GetProperty("code").GetString()!;
        Check(phone.RootElement.GetProperty("total").GetInt64() == 1 && unique.GetProperty("phone").GetString() == "0900123456", "Snapshot phone keeps leading0 and tenant scope");
        Check(unique.GetProperty("itemCount").GetInt64() == 3 && unique.GetProperty("firstProduct").GetProperty("name").GetString() == "Sản phẩm 0", "Stable first product preview and count");
        using var lower = await Get(client, "?q=" + code.ToLowerInvariant()); Check(lower.RootElement.GetProperty("total").GetInt64() == 1, "Lowercase pasted code matches");
        using var name = await Get(client, "?q=" + Uri.EscapeDataString("Khách 01")); Check(name.RootElement.GetProperty("total").GetInt64() == 1, "Snapshot recipient name search");
        using var day = await Get(client, "?from=2026-10-27T17:00:00Z&to=2026-10-28T17:00:00Z");
        Check(day.RootElement.GetProperty("total").GetInt64() == 2 && day.RootElement.GetProperty("summary").GetProperty("customerReportedPaidValueVnd").GetString() == "11", "VN day includes last tick and excludes exact end");
        using var huge = await Get(client, "?from=2025-01-01T00:00:00Z&to=2025-01-02T00:00:00Z");
        Check(huge.RootElement.GetProperty("summary").GetProperty("customerReportedPaidValueVnd").GetString() == "18446744073709551614", "Aggregate beyond bigint remains exact string");
        foreach (var term in new[] { "%", "_", "[", "~" }) { using var literal = await Get(client, "?from=2025-02-01T00:00:00Z&to=2025-02-02T00:00:00Z&q=" + Uri.EscapeDataString(term)); Check(literal.RootElement.GetProperty("total").GetInt64() == 1, "Literal wildcard search " + term); }
        foreach (var size in new[] { 10,25,50,100 }) { using var p = await Get(client, "?pageSize=" + size); Check(p.RootElement.GetProperty("pageSize").GetInt32() == size, "Allowed page size " + size); }
        using var clamped = await Get(client, "?pageSize=10&page=2147483647"); Check(clamped.RootElement.GetProperty("page").GetInt32() == 4, "Huge valid page clamps without offset overflow");
        using var empty = await Get(client, "?q=does-not-exist&page=5"); Check(empty.RootElement.GetProperty("total").GetInt64() == 0 && empty.RootElement.GetProperty("page").GetInt32() == 1, "Empty cohort uses page1");
        foreach (var query in new[] { "?page=0", "?page=-1", "?page=999999999999999", "?pageSize=11", "?status=bank_verified", "?from=bad&to=bad", "?from=2026-10-29T17:00:00Z&to=2026-10-28T17:00:00Z", "?from=2026-10-27T17:00:00Z", "?q=" + new string('a',201) })
            Check((await client.GetAsync("/api/orders" + query)).StatusCode == HttpStatusCode.BadRequest, "Invalid API query rejected: " + query[..Math.Min(query.Length,60)]);
        Check(!root.ToString().Contains("Địa chỉ riêng tư") && !root.ToString().Contains("snapshotJson") && !root.ToString().Contains("accountNumber"), "List does not expose address/bank/raw snapshot");
        foreach (var role in new[] { "admin", "sale" }) { client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "orders-" + role); using var r = await Get(client, "?q=Kh%C3%A1ch"); Check(r.RootElement.GetProperty("total").GetInt64() == 31, role + " can list"); }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "orders-foreign"); using var foreign = await Get(client); Check(foreign.RootElement.GetProperty("total").GetInt64() == 1, "Foreign tenant sees own cohort only");
        foreach (var token in new[] { "orders-empty", "orders-viewer", "orders-password-change", "" }) { client.DefaultRequestHeaders.Authorization = token.Length == 0 ? null : new AuthenticationHeaderValue("Bearer", token); Check((await client.GetAsync("/api/orders")).StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, "Missing tenant/role/session denied"); }
    }
}
