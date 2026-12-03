using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

internal static partial class PaymentChecks
{
    private static async Task OrderHttpChecks(HttpClient client)
    {
        var path = "/api/orders/" + browserOrderId;
        client.DefaultRequestHeaders.Authorization = null;
        Check((await client.GetAsync(path)).StatusCode == HttpStatusCode.Unauthorized, "Anonymous order denied");
        foreach (var token in new[] { "foreign", "empty", "viewer", "password-change" }) {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "fixture-" + token);
            Check((await client.GetAsync(path)).StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, token + " order denied");
            Check((await client.GetAsync(path + "/payment-evidence")).StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, token + " evidence denied");
            Check((await client.PostAsJsonAsync(path + "/report-payment", new { sourceMessageId = browserReportSourceId, expectedModeRevision = 1 })).StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, token + " report denied");
        }
        foreach (var role in new[] { "admin", "sale" }) {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "fixture-" + role);
            var response = await client.GetAsync(path); var json = await response.Content.ReadAsStringAsync();
            Check(response.StatusCode == HttpStatusCode.OK && json.Contains("not_integrated") && json.Contains("320000") && !json.Contains("snapshotJson"), role + " gets typed order snapshot with QR deferred");
            Check(response.Headers.CacheControl?.NoStore == true, "Order is private no-store");
        }
        Check((await client.GetAsync(path + "/payment-evidence?pageSize=101")).StatusCode == HttpStatusCode.BadRequest, "Evidence pagination bounded");
        using var page = JsonDocument.Parse(await client.GetStringAsync(path + "/payment-evidence?pageSize=25"));
        var cursor = page.RootElement.GetProperty("nextBeforeSequence").GetInt64();
        Check(!page.RootElement.GetProperty("items").EnumerateArray().Any(i => i.GetProperty("id").GetGuid() == browserReportSourceId), "Old report source absent from newest25");
        for (var count = 0; count < 4; count++) {
            using var next = JsonDocument.Parse(await client.GetStringAsync(path + "/payment-evidence?pageSize=25&beforeSequence=" + cursor));
            if (next.RootElement.GetProperty("items").EnumerateArray().Any(i => i.GetProperty("id").GetGuid() == browserReportSourceId)) { passed++; break; }
            if (next.RootElement.GetProperty("nextBeforeSequence").ValueKind == JsonValueKind.Null) throw new Exception("FAIL old evidence is reachable");
            cursor = next.RootElement.GetProperty("nextBeforeSequence").GetInt64();
        }
        Check((await client.PostAsJsonAsync(path + "/report-payment", new { sourceMessageId = browserReportSourceId, expectedModeRevision = 0 })).StatusCode == HttpStatusCode.Conflict, "Stale human mode revision conflicts");
        Check((await client.PostAsJsonAsync(path + "/report-payment", new { sourceMessageId = Guid.Empty, expectedModeRevision = 1 })).StatusCode == HttpStatusCode.BadRequest, "Missing evidence rejected");
        // Browser exercises the valid POST later against this still-awaiting order.
        await using var db = Db();
        Check((await db.Orders.SingleAsync(o => o.Id == browserOrderId)).PaymentStatus == "awaiting_payment", "Denied requests leave business state unchanged");
        var target = await db.Orders.AsNoTracking().FirstAsync(o => o.PaymentStatus == "awaiting_payment" && o.Id != browserOrderId);
        var source = await Evidence(target.ConversationId, "tôi đã thanh toán đơn " + target.Code);
        var mode = await db.Conversations.Where(c => c.Id == target.ConversationId).Select(c => c.ModeRevision).SingleAsync();
        Check((await client.PostAsJsonAsync($"/api/chat/conversations/{target.ConversationId}/takeover", new { expectedRevision = mode })).IsSuccessStatusCode, "Actual human takeover for payment report");
        var requests = new[] { "admin", "sale" }.Select(role => {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders/" + target.Id + "/report-payment") {
                Content = JsonContent.Create(new { sourceMessageId = source.Id, expectedModeRevision = mode + 1 }) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "fixture-" + role); return request;
        }).ToArray();
        var responses = await Task.WhenAll(requests.Select(client.SendAsync));
        Check(responses.All(r => r.StatusCode == HttpStatusCode.OK), "Concurrent Admin/Sale report POSTs return same business result");
        Check(await db.Notifications.CountAsync(n => n.OrderId == target.Id) == 1 && await db.OrderEvents.CountAsync(e => e.OrderId == target.Id && e.Kind == "customer_reported_paid") == 1, "HTTP race produces one event/notification");
        var notification = await db.Notifications.Where(n => n.OrderId == target.Id).Select(n => n.Id).SingleAsync();
        Check((await client.PostAsJsonAsync($"/api/notifications/{notification}/read", new { })).IsSuccessStatusCode, "Notification mark-read uses persisted fixture staff");
        Check((await client.PostAsJsonAsync($"/api/notifications/{notification}/read", new { })).IsSuccessStatusCode, "Notification mark-read is idempotent");
        Check(await db.NotificationReads.CountAsync(r => r.NotificationId == notification) == 1, "One per-user read receipt after duplicate marks");
    }
}
