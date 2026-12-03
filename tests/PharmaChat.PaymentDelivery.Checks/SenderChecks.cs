using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PharmaChat.Api.Services;

internal static partial class PaymentChecks
{
    private static async Task SenderChecks()
    {
        await using var db = Db();
        foreach (var (status, body, expected) in new[] {
            (200, "{\"message_id\":\"fixture-mid\"}", "sent"), (200, "{}", "delivery_unknown"),
            (200, "[]", "delivery_unknown"), (200, "not-json", "delivery_unknown"),
            (429, "{\"error\":{\"code\":4}}", "retry"), (500, "{\"error\":{\"is_transient\":true}}", "retry"),
            (403, "{\"error\":{\"code\":190}}", "failed"), (400, "{\"error\":{\"code\":100}}", "failed"),
            (400, "{\"error\":{\"code\":\"bad-shape\"}}", "failed"), (500, "{}", "delivery_unknown") })
        {
            foreach (var image in new[] { false, true })
            {
                var transport = new GraphFake(status, body);
                var service = new MetaService(db, transport, new ConfigurationBuilder().Build(), NullLogger<MetaService>.Instance);
                var result = image ? await service.SendImageAsync("fixture-token", "recipient-1", new Uri("https://fixture.invalid/immutable.png")) :
                    await service.SendMessageAsync("fixture-token", "recipient-1", "Tin tư vấn");
                Check(result.Status == expected, $"Graph {(image ? "image" : "text")} {status}/{body} -> {expected}");
                using var payload = JsonDocument.Parse(transport.Body!);
                Check(payload.RootElement.GetProperty("recipient").GetProperty("id").GetString() == "recipient-1", "Exact Graph recipient");
                var message = payload.RootElement.GetProperty("message");
                Check(image ? message.GetProperty("attachment").GetProperty("type").GetString() == "image" &&
                    message.GetProperty("attachment").GetProperty("payload").GetProperty("url").GetString() == "https://fixture.invalid/immutable.png" && !message.TryGetProperty("text", out _) :
                    message.GetProperty("text").GetString() == "Tin tư vấn", "Graph message shape");
            }
        }
        var timeout = new GraphFake(0, "");
        var timed = new MetaService(db, timeout, new ConfigurationBuilder().Build(), NullLogger<MetaService>.Instance);
        Check((await timed.SendImageAsync("fixture-token", "recipient", new Uri("https://fixture.invalid/image"))).Status == "delivery_unknown", "Image timeout is unknown");
    }
    private sealed class GraphFake(int status, string body) : HttpMessageHandler, IHttpClientFactory
    {
        public string? Body { get; private set; }
        public HttpClient CreateClient(string name) => new(this, false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = await request.Content!.ReadAsStringAsync(ct);
            if (status == 0) throw new TaskCanceledException("fixture timeout");
            return new((HttpStatusCode)status) { Content = new StringContent(body) };
        }
    }
}
