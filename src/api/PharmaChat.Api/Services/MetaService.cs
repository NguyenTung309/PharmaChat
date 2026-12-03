using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Integrations;

namespace PharmaChat.Api.Services;

public sealed class MetaService
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<MetaService> _logger;
    private const string GraphApiBase = "https://graph.facebook.com/v19.0";
    private const string FacebookOAuthUrl = "https://www.facebook.com/v19.0/dialog/oauth";
    // Events the webhook handler actually processes — see MetaEndpoints.HandleWebhookAsync.
    // Meta stops delivering any field not listed here.
    private const string SubscribedFields = "messages,messaging_postbacks,messaging_optins";
    private static readonly TimeSpan StateTtl = TimeSpan.FromMinutes(10);

    public MetaService(AppDbContext db, IHttpClientFactory httpFactory, IConfiguration config, ILogger<MetaService> logger)
    {
        _db = db;
        _httpFactory = httpFactory;
        _config = config;
        _logger = logger;
    }

    // --- OAuth Flow ---

    public async Task<string> GenerateOAuthStateAsync(Guid tenantId, Guid userId)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
        var state = MetaOAuthState.Create(tenantId, userId, hash, DateTimeOffset.UtcNow.Add(StateTtl));
        _db.MetaOAuthStates.Add(state);
        await _db.SaveChangesAsync();
        return raw;
    }

    // Facebook Login scopes. The two instagram_* scopes do not exist in v19 —
    // Instagram messaging is reached through Page scopes, so requesting them
    // makes the OAuth dialog render "Invalid Scopes" and abort. Gate them behind
    // Meta:Scopes so adding IG later does not need another code change.
    private const string DefaultScopes =
        "pages_show_list,pages_messaging,pages_manage_metadata";
    private const string InstagramScopes = "instagram_basic,instagram_manage_messages";

    public string BuildFacebookOAuthUrl(string state)
    {
        var appId = _config["Meta:AppId"] ?? throw new InvalidOperationException("Meta:AppId not configured");
        var redirectUri = _config["Meta:RedirectUri"] ?? throw new InvalidOperationException("Meta:RedirectUri not configured");
        var scopes = _config["Meta:Scopes"] is { Length: > 0 } custom
            ? custom
            : DefaultScopes + (_config.GetValue("Meta:EnableInstagram", false) ? "," + InstagramScopes : "");
        // state is base64, so it can contain '+' and '='. Unescaped, Facebook's
        // redirect echo makes ASP.NET decode '+' as a space and the state hash
        // no longer matches → "Invalid OAuth state".
        return $"{FacebookOAuthUrl}?client_id={appId}&redirect_uri={Uri.EscapeDataString(redirectUri)}&state={Uri.EscapeDataString(state)}&scope={scopes}&response_type=code";
    }

    public async Task<MetaConnection> ExchangeCodeAsync(string code, string state, CancellationToken ct)
    {
        var stateHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state))).ToLowerInvariant();
        // OAuth callback is anonymous (no JWT) — state hashes are globally unique, so ignore tenant filter.
        var oauthState = await _db.MetaOAuthStates.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.StateHash == stateHash, ct)
            ?? throw new InvalidOperationException("Invalid OAuth state");
        if (!oauthState.TryConsume()) throw new InvalidOperationException("OAuth state expired or already used");
        await _db.SaveChangesAsync(ct);

        var appId = _config["Meta:AppId"] ?? throw new InvalidOperationException("Meta:AppId not configured");
        var appSecret = _config["Meta:AppSecret"] ?? throw new InvalidOperationException("Meta:AppSecret not configured");
        var redirectUri = _config["Meta:RedirectUri"] ?? throw new InvalidOperationException("Meta:RedirectUri not configured");

        var tokenUrl = $"{GraphApiBase}/oauth/access_token?client_id={appId}&redirect_uri={Uri.EscapeDataString(redirectUri)}&client_secret={appSecret}&code={Uri.EscapeDataString(code)}";
        var token = await GraphGetAsync<FBTokenResp>(tokenUrl, "", "code exchange", ct);

        var longLivedUrl = $"{GraphApiBase}/oauth/access_token?grant_type=fb_exchange_token&client_id={appId}&client_secret={appSecret}&fb_exchange_token={token.AccessToken}";
        var ll = await GraphGetAsync<FBTokenResp>(longLivedUrl, "", "long-lived token exchange", ct);

        // v19 has no "business" field on the User object — requesting it made /me
        // 400, which surfaced as the opaque "Failed to get user info". The correct
        // name is client_business_id. If Meta refuses that field for a plain login
        // token, degrade to id-only rather than fail the whole connect: the business
        // id is display metadata, not something the messaging path depends on.
        FBMeResp me;
        try
        {
            me = await GraphGetAsync<FBMeResp>($"{GraphApiBase}/me?fields=id,client_business_id", ll.AccessToken, "read user info", ct);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning("client_business_id rejected, retrying with id only: {Error}", ex.Message);
            me = await GraphGetAsync<FBMeResp>($"{GraphApiBase}/me?fields=id", ll.AccessToken, "read user info", ct);
        }

        var enc = EncryptToken(ll.AccessToken);
        var scopes = JsonSerializer.Serialize(new[] { "pages_show_list", "pages_messaging" });
        // A long-lived user token carries expires_in (~60 days). Recording it is what
        // lets the UI show a real expiry instead of null forever.
        var expiresAt = ll.ExpiresIn > 0
            ? DateTimeOffset.UtcNow.AddSeconds(ll.ExpiresIn)
            : (DateTimeOffset?)null;

        // Re-connecting must not pile up rows — GetConnectionAsync takes FirstOrDefault
        // and would otherwise pick an arbitrary one of them.
        var existing = await _db.MetaConnections
            .FirstOrDefaultAsync(c => c.TenantId == oauthState.TenantId && c.Status != "disconnected", ct);

        MetaConnection conn;
        if (existing is not null)
        {
            existing.UpdateAuthorization(me.ClientBusinessId ?? string.Empty, me.Id, enc, scopes, expiresAt, null);
            conn = existing;
        }
        else
        {
            conn = MetaConnection.Create(oauthState.TenantId, me.ClientBusinessId ?? string.Empty, me.Id, enc, scopes);
            _db.MetaConnections.Add(conn);
        }

        await _db.SaveChangesAsync(ct);
        return conn;
    }

    // --- Page Sync ---

    public async Task<List<MetaAsset>> SyncPagesAsync(Guid tenantId, CancellationToken ct)
    {
        var conn = await _db.MetaConnections.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Status == "active", ct)
            ?? throw new InvalidOperationException("No active Meta connection");
        var token = DecryptToken(conn.AccessTokenEnc);

        var resp = await GraphGetAsync<FBPagesResp>(
            $"{GraphApiBase}/me/accounts?fields=id,name,access_token", token, "fetch pages", ct);

        var existing = await _db.MetaAssets.Where(a => a.ConnectionId == conn.Id && a.AssetType == "page").ToListAsync(ct);
        var result = new List<MetaAsset>();
        var isFirst = existing.Count == 0;

        foreach (var page in resp.Data)
        {
            var ex = existing.FirstOrDefault(p => p.ExternalId == page.Id);
            if (ex is not null)
            {
                ex.Update(page.Name, EncryptToken(page.AccessToken));
                result.Add(ex);
            }
            else
            {
                var a = MetaAsset.CreatePage(tenantId, conn.Id, page.Id, page.Name, EncryptToken(page.AccessToken), isFirst);
                _db.MetaAssets.Add(a);
                result.Add(a);
                isFirst = false;
            }
        }

        foreach (var ex in existing.Where(e => !result.Any(r => r.ExternalId == e.ExternalId)))
            ex.Deactivate();

        await _db.SaveChangesAsync(ct);
        return result;
    }

    // --- Page Webhook Subscription ---
    // Meta requires each Page to subscribe to the app's webhook before it will deliver
    // any event for that Page — syncing pages alone is not enough. The Page access token
    // is the credential for this call; it comes from /me/accounts during SyncPagesAsync.
    public async Task SubscribePageWebhooksAsync(Guid tenantId, CancellationToken ct)
    {
        var conn = await _db.MetaConnections.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Status == "active", ct)
            ?? throw new InvalidOperationException("No active Meta connection");
        var pages = await _db.MetaAssets.Where(a => a.TenantId == tenantId && a.IsActive && a.AssetType == "page").ToListAsync(ct);
        if (pages.Count == 0)
            throw new InvalidOperationException("No pages synced yet — call /admin/meta/sync first");

        var results = new List<(string PageId, string Name, bool Ok, string? Error)>();

        foreach (var page in pages)
        {
            var token = DecryptToken(page.AccessTokenEnc);
            var url = $"{GraphApiBase}/{page.ExternalId}/subscribed_apps?subscribed_fields={Uri.EscapeDataString(SubscribedFields)}";
            try
            {
                await GraphPostAsync(url, token, "subscribe page", ct);
                results.Add((page.ExternalId, page.Name, true, null));
                _logger.LogInformation("Page {PageId} ({Name}) subscribed to webhook fields {Fields}", page.ExternalId, page.Name, SubscribedFields);
            }
            catch (InvalidOperationException ex)
            {
                results.Add((page.ExternalId, page.Name, false, ex.Message));
                _logger.LogWarning("subscribed_apps failed for page {PageId}: {Error}", page.ExternalId, ex.Message);
            }
        }

        var failed = results.Where(r => !r.Ok).ToList();
        if (failed.Count == results.Count)
            throw new InvalidOperationException(
                $"Subscribe failed for all {failed.Count} page(s). First error: {failed[0].PageId}: {failed[0].Error}");
    }

    public async Task<object> GetWebhookSubscriptionStatusAsync(string pageExternalId, CancellationToken ct)
    {
        var page = await GetPageByExternalIdAsync(pageExternalId, ct)
            ?? throw new InvalidOperationException($"Page {pageExternalId} not found");
        
        var token = DecryptToken(page.AccessTokenEnc);
        var url = $"{GraphApiBase}/{page.ExternalId}/subscribed_apps";
        var client = _httpFactory.CreateClient("meta");
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Failed to get subscription status: {ExtractGraphError(body)}");
        
        try
        {
            using var doc = JsonDocument.Parse(body);
            var subscribedFields = new List<string>();
            var isSubscribed = false;
            
            if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            {
                foreach (var app in data.EnumerateArray())
                {
                    if (app.TryGetProperty("subscribed_fields", out var fields) && fields.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var field in fields.EnumerateArray())
                        {
                            if (field.ValueKind == JsonValueKind.String)
                                subscribedFields.Add(field.GetString() ?? "");
                        }
                    }
                    if (app.TryGetProperty("id", out var id))
                    {
                        var appId = id.GetString();
                        if (!string.IsNullOrEmpty(appId))
                            isSubscribed = subscribedFields.Count > 0;
                    }
                }
            }
            
            return new
            {
                page_external_id = page.ExternalId,
                page_name = page.Name,
                is_subscribed = isSubscribed,
                subscribed_fields = subscribedFields,
                has_required_fields = subscribedFields.Contains("messages") && subscribedFields.Contains("messaging_postbacks"),
                response = body
            };
        }
        catch (JsonException ex)
        {
            return new
            {
                page_external_id = page.ExternalId,
                page_name = page.Name,
                is_subscribed = false,
                error = $"Failed to parse response: {ex.Message}",
                response = body
            };
        }
    }

    public async Task<object> VerifyWebhookDeliveryAsync(Guid tenantId, CancellationToken ct)
    {
        // This is a placeholder for future webhook delivery tracking.
        // Facebook doesn't provide a direct API to check webhook delivery history,
        // so we need to track this in our own system.
        
        var conn = await GetConnectionAsync(tenantId, ct);
        var pages = await GetPagesAsync(tenantId, ct);
        
        var results = new List<object>();
        foreach (var page in pages)
        {
            try
            {
                var status = await GetWebhookSubscriptionStatusAsync(page.ExternalId, ct);
                results.Add(status);
            }
            catch (Exception ex)
            {
                results.Add(new
                {
                    page_external_id = page.ExternalId,
                    page_name = page.Name,
                    is_subscribed = false,
                    error = ex.Message
                });
            }
        }
        
        return new
        {
            connection_status = conn?.Status ?? "disconnected",
            page_count = pages.Count,
            pages = results,
            summary = new
            {
                subscribed_count = results.Count(r => 
                    r.GetType().GetProperty("is_subscribed")?.GetValue(r) as bool? == true),
                not_subscribed_count = results.Count(r => 
                    r.GetType().GetProperty("is_subscribed")?.GetValue(r) as bool? == false),
                error_count = results.Count(r => 
                    r.GetType().GetProperty("error")?.GetValue(r) != null)
            }
        };
    }
    // --- Graph API plumbing ---
    // Every earlier call site did `IsSuccessStatusCode ? deserialize : throw "<generic>"`,
    // which discarded Meta's {"error":{"message":...}} body. Failures were therefore
    // undebuggable ("Failed to get user info"). One helper surfaces the real message.

    private async Task<T> GraphGetAsync<T>(string url, string bearer, string what, CancellationToken ct)
        => await SendGraphAsync<T>(HttpMethod.Get, url, bearer, what, ct);

    private async Task GraphPostAsync(string url, string bearer, string what, CancellationToken ct)
    {
        var client = _httpFactory.CreateClient("meta");
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
        var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"{what} failed (HTTP {(int)resp.StatusCode}): {ExtractGraphError(body)}");
    }

    private async Task<T> SendGraphAsync<T>(HttpMethod method, string url, string bearer, string what, CancellationToken ct)
    {
        var client = _httpFactory.CreateClient("meta");
        using var req = new HttpRequestMessage(method, url);
        if (bearer.Length > 0)
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);

        var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"{what} failed (HTTP {(int)resp.StatusCode}): {ExtractGraphError(body)}");

        return JsonSerializer.Deserialize<T>(body, JsonOpts)
            ?? throw new InvalidOperationException($"{what} returned no content");
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private static string ExtractGraphError(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "(empty response)";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var msg))
                    return msg.GetString() ?? body;
                if (err.ValueKind == JsonValueKind.String)
                    return err.GetString() ?? body;
            }
            return body.Length > 500 ? body[..500] + "…" : body;
        }
        catch (JsonException)
        {
            return body.Length > 500 ? body[..500] + "…" : body;
        }
    }

    // --- Connection Management ---

    public async Task<MetaConnection?> GetConnectionAsync(Guid tenantId, CancellationToken ct)
        => await _db.MetaConnections.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Status != "disconnected", ct);

    public async Task<List<MetaAsset>> GetPagesAsync(Guid tenantId, CancellationToken ct)
        => await _db.MetaAssets.Where(a => a.TenantId == tenantId && a.IsActive).ToListAsync(ct);

    public async Task<MetaAsset?> GetPageByExternalIdAsync(string externalId, CancellationToken ct)
    {
        // Called by the anonymous webhook before the tenant is known — the page's
        // TenantId determines which tenant the event belongs to.
        return await _db.MetaAssets.IgnoreQueryFilters()
            .SingleOrDefaultAsync(a => a.ExternalId == externalId && a.AssetType == "page" && a.IsActive, ct);
    }

    public async Task DisconnectAsync(Guid tenantId, CancellationToken ct)
    {
        var conn = await _db.MetaConnections.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Status != "disconnected", ct);
        if (conn is not null)
        {
            conn.Disconnect();
            var pages = await _db.MetaAssets.Where(a => a.ConnectionId == conn.Id).ToListAsync(ct);
            foreach (var p in pages) p.Deactivate();
            await _db.SaveChangesAsync(ct);
        }
    }

    // --- Outbound: Send Message via Graph API ---

    public Task<MetaSendResult> SendMessageAsync(string pageAccessToken, string recipientPsid, string text, CancellationToken ct = default) =>
        SendAsync(pageAccessToken, recipientPsid, new { text }, ct);

    public Task<MetaSendResult> SendImageAsync(string pageAccessToken, string recipientPsid, Uri trustedImageUri, CancellationToken ct = default)
    {
        ValidateImageUri(trustedImageUri);
        return SendAsync(pageAccessToken, recipientPsid, new { attachment = new { type = "image", payload = new { url = trustedImageUri.AbsoluteUri } } }, ct);
    }

    internal static void ValidateImageUri(Uri trustedImageUri)
    {
        if (!trustedImageUri.IsAbsoluteUri || (trustedImageUri.Scheme != "https" && !(trustedImageUri.Scheme == "http" && trustedImageUri.IsLoopback)) ||
            !string.IsNullOrEmpty(trustedImageUri.UserInfo) || !string.IsNullOrEmpty(trustedImageUri.Fragment)) throw new ArgumentException("Invalid image transport.");
    }

    private async Task<MetaSendResult> SendAsync(string pageAccessToken, string recipientPsid, object message, CancellationToken ct)
    {
        var client = _httpFactory.CreateClient("meta");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{GraphApiBase}/me/messages")
        {
            Content = JsonContent.Create(new { recipient = new { id = recipientPsid }, message })
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", pageAccessToken);
        try
        {
            using var response = await client.SendAsync(request, ct);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (json.RootElement.ValueKind != JsonValueKind.Object) return new("delivery_unknown");
            if (response.IsSuccessStatusCode)
            {
                if (json.RootElement.TryGetProperty("message_id", out var id) && id.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(id.GetString()) && id.GetString()!.Length <= 256)
                    return new("sent", id.GetString());
                return new("delivery_unknown");
            }
            // Only a structured Graph rejection proves the message was rejected.
            if (!json.RootElement.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
                return new("delivery_unknown");
            var transient = response.StatusCode == HttpStatusCode.TooManyRequests ||
                (int)response.StatusCode >= 500 || (error.TryGetProperty("is_transient", out var flag) && flag.ValueKind == JsonValueKind.True);
            var code = error.TryGetProperty("code", out var errorCode) && errorCode.ValueKind == JsonValueKind.Number && errorCode.TryGetInt32(out var parsedCode) ? parsedCode : 0;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden || code is 10 or 100 or 102 or 190 or 200)
                transient = false;
            var delay = response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow);
            return new(transient ? "retry" : "failed", RetryAfter: delay);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            return new("delivery_unknown");
        }
    }

    // --- Encryption ---

    public string EncryptToken(string plainText)
    {
        var key = GetEncryptionKey();
        var iv = RandomNumberGenerator.GetBytes(16);
        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        using var enc = aes.CreateEncryptor();
        var encrypted = enc.TransformFinalBlock(Encoding.UTF8.GetBytes(plainText), 0, plainText.Length);
        return Convert.ToBase64String(iv.Concat(encrypted).ToArray());
    }

    public string DecryptToken(string cipherBase64)
    {
        var full = Convert.FromBase64String(cipherBase64);
        var key = GetEncryptionKey();
        var iv = full[..16];
        var cipher = full[16..];
        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        using var dec = aes.CreateDecryptor();
        return Encoding.UTF8.GetString(dec.TransformFinalBlock(cipher, 0, cipher.Length));
    }

    private byte[] GetEncryptionKey()
    {
        var keyStr = _config["Meta:EncryptionKey"] ?? throw new InvalidOperationException("Meta:EncryptionKey not configured");
        var keyBytes = Encoding.UTF8.GetBytes(keyStr);
        return keyBytes.Length >= 32 ? keyBytes[..32] : SHA256.HashData(keyBytes);
    }

    // --- Internal DTOs ---

    internal sealed class FBTokenResp { [JsonPropertyName("access_token")] public string AccessToken { get; set; } = ""; [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; } }
    internal sealed class FBMeResp
    {
        public string Id { get; set; } = "";
        // Meta spells it client_business_id; null for a personal login with no Business.
        [JsonPropertyName("client_business_id")] public string? ClientBusinessId { get; set; }
    }
    internal sealed class FBPagesResp { public List<FBPage> Data { get; set; } = []; }
    internal sealed class FBPage { public string Id { get; set; } = ""; public string Name { get; set; } = ""; [JsonPropertyName("access_token")] public string AccessToken { get; set; } = ""; }
    internal sealed class FBSendMessageResp { [JsonPropertyName("message_id")] public string MessageId { get; set; } = ""; }
}

public sealed record MetaSendResult(string Status, string? ProviderMessageId = null, TimeSpan? RetryAfter = null);
