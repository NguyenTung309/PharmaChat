using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using PharmaChat.Api.Hubs;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Integrations;

namespace PharmaChat.Api.Endpoints;

public static class MetaEndpoints
{
    public static IEndpointRouteBuilder MapMeta(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/meta").WithTags("Meta Admin").RequireAuthorization();
        admin.MapPost("/config", SaveConfigAsync);
        admin.MapPost("/connect", ConnectAsync);
        // Facebook redirects the *browser* here, so no Bearer token is sent —
        // the group-level RequireAuthorization would 401 before ExchangeCodeAsync
        // runs. The OAuth state parameter is the actual auth for this endpoint.
        admin.MapGet("/callback", CallbackAsync).AllowAnonymous();
        admin.MapPost("/sync", SyncPagesAsync);
        admin.MapPost("/subscribe", SubscribeAsync);
        admin.MapGet("/status", GetStatusAsync);
        admin.MapPost("/diagnostics", RunDiagnosticsAsync);
        admin.MapDelete("/", DisconnectAsync);

        var webhook = app.MapGroup("/api/webhooks/meta").WithTags("Meta Webhook");
        webhook.MapGet("/", VerifyWebhookAsync);
        webhook.MapPost("/", HandleWebhookAsync);
        return app;
    }

    // --- Admin Endpoints ---

    private static async Task<IResult> SaveConfigAsync(
        [FromBody] MetaConfigRequest request, ClaimsPrincipal user, AppDbContext db, ITenantAccessor tenant)
    {
        var existing = await db.MetaConfigs.FirstOrDefaultAsync(c => c.TenantId == tenant.TenantId);
        if (existing is not null)
            existing.UpdateCredentials(request.AppId, request.AppSecret, request.ConfigurationId, request.RedirectUri);
        else
        {
            var cfg = MetaConfig.Create(tenant.TenantId, request.AppId, request.AppSecret, request.ConfigurationId);
            if (request.RedirectUri is not null)
                cfg.UpdateCredentials(request.AppId, request.AppSecret, request.ConfigurationId, request.RedirectUri);
            db.MetaConfigs.Add(cfg);
        }
        await db.SaveChangesAsync();
        return Results.Ok(new { status = "saved" });
    }

    private static async Task<IResult> ConnectAsync(
        ClaimsPrincipal user, MetaService metaService, ITenantAccessor tenant)
    {
        var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId)) return Results.Unauthorized();
        var state = await metaService.GenerateOAuthStateAsync(tenant.TenantId, userId);
        var url = metaService.BuildFacebookOAuthUrl(state);
        return Results.Ok(new MetaOAuthUrlResponse(url, state));
    }

    private static async Task<IResult> CallbackAsync(
        [FromQuery] string? code, [FromQuery] string? state, MetaService metaService)
    {
        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state))
        {
            var errorHtml = RenderOAuthErrorPage("Thiếu tham số", "Không tìm thấy code hoặc state. Vui lòng thử kết nối lại.");
            return Results.Content(errorHtml, "text/html; charset=utf-8");
        }
        try
        {
            var conn = await metaService.ExchangeCodeAsync(code, state, CancellationToken.None);
            var successHtml = RenderOAuthSuccessPage(conn.Id.ToString(), conn.ClientBusinessId);
            return Results.Content(successHtml, "text/html; charset=utf-8");
        }
        catch (InvalidOperationException ex)
        {
            var errorHtml = RenderOAuthErrorPage("Lỗi kết nối", ex.Message);
            return Results.Content(errorHtml, "text/html; charset=utf-8");
        }
    }

    private static async Task<IResult> SyncPagesAsync(
        ClaimsPrincipal user, MetaService metaService, ITenantAccessor tenant)
    {
        try
        {
            var pages = await metaService.SyncPagesAsync(tenant.TenantId, CancellationToken.None);
            var dtos = pages.Select(p => new MetaPageDto(p.Id, p.ExternalId, p.Name, p.IsDefault)).ToList();
            return Results.Ok(new MetaSyncResponse(dtos.Count, dtos));
        }
        catch (InvalidOperationException ex) { return Results.BadRequest(new MetaErrorResponse(ex.Message)); }
    }

    private static async Task<IResult> SubscribeAsync(
        ClaimsPrincipal user, MetaService metaService, ITenantAccessor tenant, CancellationToken ct)
    {
        try
        {
            await metaService.SubscribePageWebhooksAsync(tenant.TenantId, ct);
            return Results.Ok(new { status = "subscribed" });
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new MetaErrorResponse(ex.Message));
        }
    }

    private static async Task<IResult> GetStatusAsync(
        ClaimsPrincipal user, MetaService metaService, ITenantAccessor tenant)
    {
        var conn = await metaService.GetConnectionAsync(tenant.TenantId, CancellationToken.None);
        var pages = await metaService.GetPagesAsync(tenant.TenantId, CancellationToken.None);
        if (conn is null)
            return Results.Ok(new MetaStatusResponse("disconnected", null, null, null, null, null, []));
        var pageDtos = pages.Select(p => new MetaPageDto(p.Id, p.ExternalId, p.Name, p.IsDefault)).ToList();
        return Results.Ok(new MetaStatusResponse(conn.Status, conn.Id.ToString(), conn.ClientBusinessId, conn.CreatedAt, conn.ExpiresAt, conn.LastError, pageDtos));
    }

    private static async Task<IResult> RunDiagnosticsAsync(
        ClaimsPrincipal user, MetaService metaService, ITenantAccessor tenant, IConfiguration config, CancellationToken ct)
    {
        var diagnostics = new List<object>();
        
        // 1. Check Meta configuration
        var appId = config["Meta:AppId"] ?? "";
        var appSecret = config["Meta:AppSecret"] ?? "";
        var webhookVerifyToken = config["Meta:WebhookVerifyToken"] ?? "";
        var encryptionKey = config["Meta:EncryptionKey"] ?? "";
        
        diagnostics.Add(new
        {
            check = "meta_configuration",
            passed = !string.IsNullOrEmpty(appId) && !string.IsNullOrEmpty(appSecret) && 
                    !appSecret.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase) && 
                    !string.IsNullOrEmpty(webhookVerifyToken) && !string.IsNullOrEmpty(encryptionKey),
            details = new
            {
                appId_set = !string.IsNullOrEmpty(appId),
                appSecret_set = !string.IsNullOrEmpty(appSecret) && !appSecret.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase),
                webhookVerifyToken_set = !string.IsNullOrEmpty(webhookVerifyToken),
                encryptionKey_set = !string.IsNullOrEmpty(encryptionKey),
                webhookUrl = $"{config["Meta:RedirectUri"]?.Replace("/api/admin/meta/callback", "/api/webhooks/meta") ?? "(not configured)"}"
            }
        });
        
        // 2. Check connection status
        var conn = await metaService.GetConnectionAsync(tenant.TenantId, ct);
        diagnostics.Add(new
        {
            check = "meta_connection",
            passed = conn is not null && conn.Status == "active",
            details = new
            {
                status = conn?.Status ?? "(no connection)",
                expires_at = conn?.ExpiresAt,
                last_error = conn?.LastError
            }
        });
        
        // 3. Check synced pages
        var pages = await metaService.GetPagesAsync(tenant.TenantId, ct);
        diagnostics.Add(new
        {
            check = "meta_pages",
            passed = pages.Count > 0,
            details = new
            {
                page_count = pages.Count,
                pages = pages.Select(p => new { p.Name, p.ExternalId, p.IsDefault, p.LastSyncedAt }).ToList()
            }
        });
        
        // 4. Test webhook subscription for each page
        if (pages.Count > 0 && conn is not null)
        {
            var subscriptionResults = new List<object>();
            foreach (var page in pages)
            {
                try
                {
                    var token = metaService.DecryptToken(page.AccessTokenEnc);
                    var client = new HttpClient();
                    var url = $"https://graph.facebook.com/v19.0/{page.ExternalId}/subscribed_apps";
                    var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    
                    var response = await client.SendAsync(request, ct);
                    var body = await response.Content.ReadAsStringAsync(ct);
                    
                    if (response.IsSuccessStatusCode)
                    {
                        var result = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(body);
                        subscriptionResults.Add(new
                        {
                            page_name = page.Name,
                            page_id = page.ExternalId,
                            status = "subscribed",
                            data = result
                        });
                    }
                    else
                    {
                        subscriptionResults.Add(new
                        {
                            page_name = page.Name,
                            page_id = page.ExternalId,
                            status = "error",
                            error = body
                        });
                    }
                }
                catch (Exception ex)
                {
                    subscriptionResults.Add(new
                    {
                        page_name = page.Name,
                        page_id = page.ExternalId,
                        status = "exception",
                        error = ex.Message
                    });
                }
            }
            
            diagnostics.Add(new
            {
                check = "webhook_subscription",
                passed = subscriptionResults.All(r => 
                    r.GetType().GetProperty("status")?.GetValue(r)?.ToString() == "subscribed"),
                details = subscriptionResults
            });
        }
        
        // 5. Check Facebook App webhook configuration (manual step)
        diagnostics.Add(new
        {
            check = "facebook_app_webhook_config",
            passed = false, // Cannot check via API - requires manual verification
            details = new
            {
                message = "Manual check required: Facebook App Dashboard > Webhooks > Callback URL",
                expected_callback_url = $"{config["Meta:RedirectUri"]?.Replace("/api/admin/meta/callback", "/api/webhooks/meta") ?? "(not configured)"}",
                expected_verify_token = webhookVerifyToken.Length > 0 ? "Configured" : "Not configured",
                instructions = "Verify callback URL and verify token in Facebook App Dashboard"
            }
        });
        
        // 6. Check recent webhook activity (from logs - would need a database table to track this)
        diagnostics.Add(new
        {
            check = "recent_webhook_activity",
            passed = false, // Cannot check - would require webhook delivery tracking table
            details = new
            {
                message = "Cannot check webhook delivery history - no tracking table exists",
                suggestion = "Check API logs for 'Meta webhook POST received' entries to verify webhook is being called"
            }
        });
        
        var overallPassed = diagnostics.Count(d => d.GetType().GetProperty("passed")?.GetValue(d) as bool? == true);
        var overallTotal = diagnostics.Count;
        
        return Results.Ok(new
        {
            summary = new
            {
                total_checks = overallTotal,
                passed_checks = overallPassed,
                failed_checks = overallTotal - overallPassed,
                all_passed = overallPassed == overallTotal
            },
            diagnostics = diagnostics
        });
    }
    private static async Task<IResult> DisconnectAsync(
        ClaimsPrincipal user, MetaService metaService, ITenantAccessor tenant)
    {
        await metaService.DisconnectAsync(tenant.TenantId, CancellationToken.None);
        return Results.Ok(new { status = "disconnected" });
    }

    // --- Webhook Endpoints ---

    private static IResult VerifyWebhookAsync(
        [FromQuery(Name = "hub.mode")] string? hubMode,
        [FromQuery(Name = "hub.verify_token")] string? hubVerifyToken,
        [FromQuery(Name = "hub.challenge")] string? hubChallenge,
        IConfiguration config)
    {
        var expected = config["Meta:WebhookVerifyToken"] ?? "";
        if (hubMode == "subscribe" && hubVerifyToken == expected && hubChallenge is not null)
            return Results.Content(hubChallenge, "text/plain");
        return Results.Unauthorized();
    }

    private static async Task<IResult> HandleWebhookAsync(
        HttpContext http, IConfiguration config, IServiceScopeFactory scopes, ILogger<Program> logger)
    {
        var secret = config["Meta:AppSecret"];
        var signature = http.Request.Headers["X-Hub-Signature-256"].FirstOrDefault();
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(signature)) return Results.Unauthorized();
        // Bound the anonymous body before buffering; HMAC verifies the exact received bytes.
        using var body = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await http.Request.Body.ReadAsync(buffer, http.RequestAborted)) > 0)
        {
            if (body.Length + count > 1048576) return Results.StatusCode(413);
            body.Write(buffer, 0, count);
        }
        var bytes = body.ToArray();
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var expected = "sha256=" + Convert.ToHexString(hmac.ComputeHash(bytes)).ToLowerInvariant();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature)))
            return Results.Unauthorized();
        MetaWebhookPayload? webhook;
        try { webhook = JsonSerializer.Deserialize<MetaWebhookPayload>(bytes, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
        catch (JsonException) { return Results.BadRequest(new MetaErrorResponse("Invalid JSON")); }
        if (webhook?.Object != "page" || webhook.Entry is null) return Results.Ok(new { status = "ignored" });
        try
        {
            foreach (var entry in webhook.Entry)
            {
                if (entry is null || string.IsNullOrWhiteSpace(entry.Id) || entry.Messaging is null) continue;
                MetaAsset? page;
                await using (var lookup = scopes.CreateAsyncScope())
                    page = await lookup.ServiceProvider.GetRequiredService<MetaService>().GetPageByExternalIdAsync(entry.Id, http.RequestAborted);
                if (page is null) continue;
                foreach (var evt in entry.Messaging)
                {
                    if (evt is null || evt.Message?.IsEcho == true || evt.Recipient?.Id != entry.Id ||
                        string.IsNullOrWhiteSpace(evt.Sender?.Id) || evt.Sender.Id == entry.Id) continue;
                    var text = evt.Message?.Text ?? evt.Postback?.Payload;
                    var mid = evt.Message?.Mid ?? evt.Postback?.Mid;
                    if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(mid)) continue;
                    await using var scope = scopes.CreateAsyncScope();
                    scope.ServiceProvider.GetRequiredService<TenantAccessor>().Set(page.TenantId);
                    await scope.ServiceProvider.GetRequiredService<DurableMessageService>()
                        .ReceiveAsync(page.TenantId, entry.Id, evt.Sender.Id, mid, text, http.RequestAborted);
                }
            }
        }
        catch (ArgumentException) { return Results.BadRequest(new MetaErrorResponse("Invalid message")); }
        catch (Exception) when (!http.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning("Webhook persistence unavailable; returning failure so Meta can retry");
            return Results.StatusCode(503);
        }
        return Results.Ok(new { status = "received" });
    }

    // --- HTML Rendering Helpers ---

    private static string RenderOAuthSuccessPage(string? connectionId, string? clientBusinessId)
    {
        var html = new StringBuilder();
        html.Append(@"
<!DOCTYPE html>
<html lang=""vi"">
<head>
    <meta charset=""UTF-8"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <title>Meta Business Suite - Kết nối thành công</title>
    <style>
        body {
            font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Oxygen, Ubuntu, Cantarell, 'Open Sans', 'Helvetica Neue', sans-serif;
            background-color: #f5f7fa;
            color: #1a202c;
            margin: 0;
            padding: 20px;
            display: flex;
            justify-content: center;
            align-items: center;
            min-height: 100vh;
        }
        .container {
            background-color: white;
            border-radius: 12px;
            padding: 40px;
            box-shadow: 0 4px 20px rgba(0,0,0,0.08);
            max-width: 500px;
            width: 100%;
            text-align: center;
        }
        .success-icon {
            width: 64px;
            height: 64px;
            background-color: #48bb78;
            border-radius: 50%;
            display: flex;
            align-items: center;
            justify-content: center;
            margin: 0 auto 24px;
            color: white;
            font-size: 32px;
        }
        h1 {
            color: #1a202c;
            margin-bottom: 12px;
            font-size: 24px;
        }
        p {
            color: #4a5568;
            margin-bottom: 24px;
            line-height: 1.6;
        }
        .details {
            background-color: #f8fafc;
            border-radius: 8px;
            padding: 16px;
            margin: 20px 0;
            text-align: left;
        }
        .detail-item {
            display: flex;
            justify-content: space-between;
            margin-bottom: 8px;
        }
        .detail-label {
            color: #718096;
            font-weight: 500;
        }
        .detail-value {
            color: #2d3748;
            font-weight: 600;
        }
        .connected-label {
            display: inline-block;
            background-color: #48bb78;
            color: white;
            padding: 4px 12px;
            border-radius: 20px;
            font-size: 12px;
            font-weight: 600;
            margin-bottom: 16px;
        }
    </style>
</head>
<body>
    <div class=""container"">
        <div class=""success-icon"">✓</div>
        <div class=""connected-label"">Đã kết nối thành công</div>
        <h1>Meta Business Suite</h1>
        <p>Bạn đã kết nối tài khoản Meta của mình thành công. Tài khoản này hiện đã sẵn sàng để đồng bộ và nhận tin nhắn từ Messenger/Instagram.</p>
");
        if (!string.IsNullOrEmpty(clientBusinessId))
        {
            html.Append($@"
        <div class=""details"">
            <div class=""detail-item"">
                <span class=""detail-label"">Business ID:</span>
                <span class=""detail-value"">{clientBusinessId}</span>
            </div>
            <div class=""detail-item"">
                <span class=""detail-label"">Connection ID:</span>
                <span class=""detail-value"">{connectionId ?? "N/A"}</span>
            </div>
        </div>
");
        }
        html.Append($@"
        <p>Bạn có thể đóng cửa sổ này và quay lại ứng dụng để tiếp tục.</p>
        <a href=""javascript:window.close();"" class=""button"">Đóng cửa sổ</a>
        <br>
        <a href=""/admin/meta"" style=""color: #718096; text-decoration: none; font-size: 14px; margin-top: 16px; display: inline-block;"">Quay lại Meta Integration</a>
    </div>
</body>
</html>");
        return html.ToString();
    }

    private static string RenderOAuthErrorPage(string title, string message)
    {
        var html = new StringBuilder();
        html.Append($@"
<!DOCTYPE html>
<html lang=""vi"">
<head>
    <meta charset=""UTF-8"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <title>Meta Business Suite - {title}</title>
    <style>
        body {{
            font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Oxygen, Ubuntu, Cantarell, 'Open Sans', 'Helvetica Neue', sans-serif;
            background-color: #f5f7fa;
            color: #1a202c;
            margin: 0;
            padding: 20px;
            display: flex;
            justify-content: center;
            align-items: center;
            min-height: 100vh;
        }}
        .container {{
            background-color: white;
            border-radius: 12px;
            padding: 40px;
            box-shadow: 0 4px 20px rgba(0,0,0,0.08);
            max-width: 500px;
            width: 100%;
            text-align: center;
        }}
        .error-icon {{
            width: 64px;
            height: 64px;
            background-color: #f56565;
            border-radius: 50%;
            display: flex;
            align-items: center;
            justify-content: center;
            margin: 0 auto 24px;
            color: white;
            font-size: 32px;
        }}
        h1 {{
            color: #1a202c;
            margin-bottom: 12px;
            font-size: 24px;
        }}
        p {{
            color: #4a5568;
            margin-bottom: 24px;
            line-height: 1.6;
        }}
    </style>
</head>
<body>
    <div class=""container"">
        <div class=""error-icon"">✗</div>
        <h1>{title}</h1>
        <p>{message}</p>
        <a href=""javascript:window.close();"" style=""background-color: #3182ce; color: white; border: none; border-radius: 6px; padding: 12px 24px; font-size: 14px; font-weight: 600; text-decoration: none; display: inline-block; margin-top: 20px;"">Đóng cửa sổ</a>
        <br>
        <a href=""/admin/meta"" style=""color: #718096; text-decoration: none; font-size: 14px; margin-top: 16px; display: inline-block;"">Quay lại Meta Integration</a>
    </div>
</body>
</html>");
        return html.ToString();
    }
}
