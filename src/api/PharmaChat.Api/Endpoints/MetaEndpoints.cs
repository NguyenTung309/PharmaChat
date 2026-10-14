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
        HttpContext http,
        IConfiguration config,
        IServiceScopeFactory scopeFactory,
        ILogger<Program> logger)
    {
        logger.LogInformation("Meta webhook POST received from {RemoteIp}", http.Connection.RemoteIpAddress);

        // 1. HMAC-SHA256 verification — required (TODO#4)
        var appSecret = config["Meta:AppSecret"] ?? "";
        if (string.IsNullOrEmpty(appSecret))
        {
            logger.LogWarning("Meta:AppSecret not configured — rejecting webhook");
            return Results.Unauthorized();
        }

        var sigHeader = http.Request.Headers["X-Hub-Signature-256"].FirstOrDefault();
        if (string.IsNullOrEmpty(sigHeader))
        {
            logger.LogWarning("Meta webhook missing X-Hub-Signature-256 header — rejecting");
            return Results.Unauthorized();
        }

        http.Request.EnableBuffering();
        using var reader = new StreamReader(http.Request.Body, leaveOpen: true);
        var bodyStr = await reader.ReadToEndAsync();
        http.Request.Body.Position = 0;

        {
            var key = Encoding.UTF8.GetBytes(appSecret);
            var message = Encoding.UTF8.GetBytes(bodyStr);
            using var hmac = new HMACSHA256(key);
            var expected = "sha256=" + Convert.ToHexString(hmac.ComputeHash(message)).ToLowerInvariant();
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(sigHeader)))
            {
                logger.LogWarning("Meta webhook HMAC-SHA256 signature mismatch — rejecting. " +
                    "Expected prefix: {ExpectedPrefix}..., Got prefix: {GotPrefix}..., " +
                    "AppSecret length: {SecretLen}",
                    expected.Length > 20 ? expected[..20] : expected,
                    sigHeader.Length > 20 ? sigHeader[..20] : sigHeader,
                    appSecret.Length);
                return Results.Unauthorized();
            }
        }

        logger.LogInformation("Meta webhook HMAC verified OK, payload size: {Size} bytes", bodyStr.Length);

        // 2. Parse webhook payload
        MetaWebhookPayload? webhook;
        try
        {
            webhook = JsonSerializer.Deserialize<MetaWebhookPayload>(bodyStr, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Failed to parse Meta webhook payload");
            return Results.BadRequest(new MetaErrorResponse("Invalid JSON"));
        }

        if (webhook is null || webhook.Object != "page" || webhook.Entry is null)
        {
            logger.LogInformation("Meta webhook ignored: object={Object}, entry count={EntryCount}",
                webhook?.Object ?? "(null)", webhook?.Entry?.Count ?? 0);
            return Results.Ok(new { status = "ignored" });
        }

        logger.LogInformation("Meta webhook: object=page, {EntryCount} entries", webhook.Entry.Count);

        // 3. Process each event in its own DI scope (fire-and-forget to stay under
        //    the 20s webhook timeout).  The webhook request itself is anonymous, so
        //    the tenant is only known after the page lookup — each scope sets its own
        //    TenantAccessor before resolving tenant-scoped services.  This also fixes
        //    the previous use of the request scope after the request had completed.
        var eventCount = 0;
        foreach (var entry in webhook.Entry)
        {
            if (entry.Messaging is null)
            {
                logger.LogDebug("Meta webhook entry {EntryId} has no messaging events (feed-only?)", entry.Id);
                continue;
            }

            logger.LogInformation("Meta webhook entry {EntryId}: {EventCount} messaging events", entry.Id, entry.Messaging.Count);

            foreach (var evt in entry.Messaging)
            {
                eventCount++;
                logger.LogInformation("Processing messaging event from sender={SenderId}, hasMessage={HasMsg}, hasPostback={HasPb}",
                    evt.Sender?.Id ?? "(null)", evt.Message is not null, evt.Postback is not null);
                _ = ProcessMessagingEventAsync(evt, entry.Id, scopeFactory, logger);
            }
        }

        logger.LogInformation("Meta webhook dispatched {EventCount} messaging events for background processing", eventCount);
        return Results.Ok(new { status = "received" });
    }

    private static async Task ProcessMessagingEventAsync(
        MetaMessagingEvent evt,
        string pageId,
        IServiceScopeFactory scopeFactory,
        ILogger logger)
    {
        try
        {
            // Cross-tenant lookup: page's external id determines which tenant owns the
            // event. This MUST happen in its own scope: AppDbContext reads
            // TenantAccessor.TenantId in its constructor and bakes it into the global
            // query filter, so resolving MetaService here would freeze the tenant at
            // Guid.Empty for the rest of this scope — every later query would miss the
            // existing rows and re-insert them, hitting the unique indexes.
            MetaAsset? page;
            using (var lookupScope = scopeFactory.CreateScope())
            {
                page = await lookupScope.ServiceProvider
                    .GetRequiredService<MetaService>()
                    .GetPageByExternalIdAsync(pageId, CancellationToken.None);
                if (page is null)
                {
                    logger.LogWarning("Webhook for unknown page {PageId}", pageId);
                    return;
                }
            }

            using var scope = scopeFactory.CreateScope();
            var sp = scope.ServiceProvider;

            // Scope the tenant BEFORE resolving anything that constructs an AppDbContext.
            sp.GetRequiredService<TenantAccessor>().Set(page.TenantId);

            var metaService = sp.GetRequiredService<MetaService>();
            var chatService = sp.GetRequiredService<ChatService>();
            var agentClient = sp.GetRequiredService<AgentGrpcClient>();
            var outboundPublisher = sp.GetRequiredService<OutboundPublisher>();
            var hubContext = sp.GetRequiredService<IHubContext<ChatHub>>();

            var senderId = evt.Sender?.Id;
            var text = evt.Message?.Text ?? evt.Postback?.Payload;
            if (string.IsNullOrEmpty(senderId) || string.IsNullOrEmpty(text))
                return;

            // 4. Save inbound message
            var result = await chatService.ReceiveInboundMessageAsync(
                page.TenantId, "messenger", senderId, senderId, text);

            if (result.IsError)
            {
                logger.LogWarning("Failed to save inbound message: {Error}", result.Error);
                return;
            }

            var inbound = result.Value!;

            // 5. Broadcast inbound to sale UI via SignalR (conversation group)
            await hubContext.Clients.Group($"conversation:{inbound.ConversationId}").SendAsync("ReceiveMessage", new
            {
                conversationId = inbound.ConversationId,
                messageId = inbound.Message.Id,
                content = inbound.Message.Content,
                senderType = "contact",
                timestamp = inbound.Message.SentAt
            });

            // 6. Call AI Agent via gRPC
            await hubContext.Clients.Group($"conversation:{inbound.ConversationId}").SendAsync("TypingIndicator", new
            {
                conversationId = inbound.ConversationId,
                typingUser = "AI"
            });

            // Load existing memory facts from SQL (not Qdrant): Qdrant's contact_memories
            // collection has no upsert path yet, and SQL already holds every fact.
            IReadOnlyList<string>? contactFacts = null;
            try
            {
                contactFacts = await chatService.LoadContactFactsAsync(inbound.ContactId, CancellationToken.None);
            }
            catch (Exception factEx)
            {
                logger.LogWarning(factEx, "Failed to load contact facts for {ContactId}", inbound.ContactId);
            }

            var agentRequest = new ChatAgentRequest(
                TenantId: page.TenantId,
                ConversationId: inbound.ConversationId,
                ContactId: inbound.ContactId,
                KbModuleCode: null,
                UserText: text,
                History: [],
                SourcePlatform: "messenger",
                SenderHandle: senderId,
                ContactFacts: contactFacts is { Count: > 0 } ? contactFacts : null);

            var agentReply = await agentClient.ReplyAsync(agentRequest, CancellationToken.None);

            // 6.5 Log compliance events (block/escalate) for audit trail.
            // Only log actual compliance rule codes — skip cost_cap, exception, toxicity
            // blocks that aren't compliance-related.
            if (agentReply.Blocked || agentReply.Escalate)
            {
                var ruleCode = agentReply.BlockReason ?? (agentReply.Escalate ? "SEVERITY_ESCALATED" : "UNKNOWN");
                var isComplianceRule = ruleCode is "RX_BLOCKED" or "SEVERITY_ESCALATED" or "CURE_CLAIM_BLOCKED"
                    || ruleCode.StartsWith("toxicity", StringComparison.OrdinalIgnoreCase);
                if (isComplianceRule)
                {
                    var action = agentReply.Escalate ? "escalate" : "block";
                    await chatService.LogComplianceAsync(
                        page.TenantId,
                        inbound.ConversationId,
                        ruleCode,
                        action,
                        inbound.Message.Id);
                }
            }

            // 7. Save AI reply
            var replyResult = await chatService.SendAiReplyAsync(inbound.ConversationId, agentReply.Text);
            if (replyResult.IsError) return;

            // 7.1 Save contact memory from user message
            if (inbound.ConversationId != Guid.Empty)
            {
                try
                {
                    await chatService.SaveContactMemoryAsync(
                        page.TenantId,
                        inbound.ContactId, // real per-user contact ID, not tenant-wide
                        "conversation",
                        $"[{DateTimeOffset.UtcNow:HH:mm}] KH: {text} | AI: {agentReply.Text}");
                }
                catch (Exception memEx)
                {
                    logger.LogWarning(memEx, "Failed to save contact memory for {SenderId}", senderId);
                }

                // Invalidate cache so next fetch returns fresh memory
                await chatService.InvalidateConversationCacheAsync(inbound.ConversationId);

                // Broadcast MemoryUpdated event
                await hubContext.Clients.Group($"conversation:{inbound.ConversationId}").SendAsync("MemoryUpdated", new
                {
                    conversationId = inbound.ConversationId,
                    timestamp = DateTimeOffset.UtcNow
                });
            }

            // 8. Broadcast AI reply to sale UI
            await hubContext.Clients.Group($"conversation:{inbound.ConversationId}").SendAsync("ReceiveMessage", new
            {
                conversationId = inbound.ConversationId,
                messageId = replyResult.Value!.Id,
                content = replyResult.Value.Content,
                senderType = "agent",
                timestamp = replyResult.Value.SentAt
            });

            // 9. Publish outbound message (RabbitMQ + MassTransit → OutboundConsumer)
            var pageAccessToken = metaService.DecryptToken(page.AccessTokenEnc);
            var outboundMessage = new OutboundMessage(
                ConversationId: inbound.ConversationId,
                TenantId: page.TenantId,
                PageId: pageId,
                RecipientPsid: senderId,
                Text: agentReply.Text,
                PageAccessToken: pageAccessToken);

            await outboundPublisher.SendAsync(outboundMessage);

            logger.LogInformation("AI reply enqueued for {SenderId} on page {PageId}: {Len} chars, intent={Intent}",
                senderId, pageId, agentReply.Text.Length, agentReply.Intent);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error processing messaging event from page {PageId}", pageId);
        }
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