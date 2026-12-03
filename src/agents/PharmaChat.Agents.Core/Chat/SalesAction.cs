using System.Text.Json;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;
using System.Text.RegularExpressions;

namespace PharmaChat.Agents.Core.Chat;

public enum SalesActionKind { Unspecified, UpdateCart, RequestCheckout, ReportPayment, Escalate }
public sealed record SalesCustomerPatch(string? RecipientName = null, string? Phone = null, string? Address = null);
public sealed record SalesItemUpdate(string ProductCode, int Quantity, string EvidenceRef);
public sealed record SalesAction(SalesActionKind Kind, Guid SourceMessageId, long ExpectedCartRevision,
    SalesCustomerPatch Customer, IReadOnlyList<SalesItemUpdate> Items, long? QuoteRevision = null,
    string? QuoteFingerprint = null, string? OrderCode = null);
public sealed record SalesCartItem(string ProductCode, string Name, string Unit, int Quantity, long PriceVnd);
public sealed record SalesCartContext(long Revision, SalesCustomerPatch Customer, IReadOnlyList<SalesCartItem> Items,
    long? QuoteRevision = null, string? QuoteFingerprint = null);

public static class SalesEnvelope
{
    // Model prose has no authority to claim an order or a successful payment.
    public static bool HasUnsupportedSuccessClaim(string text) => Regex.IsMatch(VietnameseNormalizer.Normalize(text),
        @"\b(?:da (?:tao|lap|dat|chot|xac nhan) don(?: hang)?|(?:tao|lap|dat|chot) don(?: hang)? thanh cong|don(?: hang)?(?: cua (?:minh|ban|anh(?: chi)?|chi|khach hang))? da (?:duoc )?(?:tao|lap|dat|chot|xac nhan)|dat hang thanh cong|ma don(?: hang)?(?:\s+(?:la|cua|[a-z_-]*\d[a-z0-9_-]*)|\s*[:#]\s*[a-z0-9_-]+)|thanh toan thanh cong|thanh toan(?: cua (?:minh|ban|anh(?: chi)?|chi|khach hang))? da (?:duoc )?(?:nhan|ghi nhan|xac nhan)|da thanh toan|da (?:nhan|xac nhan) (?:tien|thanh toan)|payment (?:successful|confirmed|received)|order (?:created|confirmed|number))\b",
        RegexOptions.CultureInvariant);

    public static (string Text, SalesAction? Action) Parse(string json, ChatAgentRequest request, IReadOnlyList<RagChunk> citations)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 12 });
        var root = doc.RootElement;
        Fields(root, "text", "salesAction");
        var text = root.GetProperty("text").GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > 20000) throw new ArgumentException("invalid_envelope");
        if (!root.TryGetProperty("salesAction", out var value) || value.ValueKind == JsonValueKind.Null) return (text, null);
        Fields(value, "kind", "sourceMessageId", "expectedCartRevision", "customer", "items", "quoteRevision", "quoteFingerprint", "orderCode");
        var kindText = value.GetProperty("kind").GetString();
        if (!Enum.TryParse<SalesActionKind>(kindText, out var kind) || !Enum.IsDefined(kind) || kind == SalesActionKind.Unspecified || kind.ToString() != kindText)
            throw new ArgumentException("invalid_action_kind");
        var source = value.GetProperty("sourceMessageId").GetGuid();
        var revision = value.GetProperty("expectedCartRevision").GetInt64();
        if (source == Guid.Empty || source != request.MessageId || revision < 0 ||
            kind != SalesActionKind.ReportPayment && (request.Cart is null || revision != request.Cart.Revision))
            throw new ArgumentException("invalid_action_context");
        var customer = new SalesCustomerPatch();
        if (value.TryGetProperty("customer", out var patch) && patch.ValueKind != JsonValueKind.Null)
        {
            Fields(patch, "recipientName", "phone", "address");
            customer = new(String(patch, "recipientName"), String(patch, "phone"), String(patch, "address"));
        }
        var items = new List<SalesItemUpdate>();
        if (value.TryGetProperty("items", out var array))
        {
            if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > 100) throw new ArgumentException("invalid_items");
            foreach (var item in array.EnumerateArray())
            {
                Fields(item, "productCode", "quantity", "evidenceRef");
                var sku = String(item, "productCode") ?? throw new ArgumentException("invalid_product");
                var reference = String(item, "evidenceRef") ?? throw new ArgumentException("invalid_evidence");
                var quantity = item.GetProperty("quantity").GetInt32();
                var evidence = citations.SingleOrDefault(c => c.EvidenceRef == reference);
                if (quantity <= 0 || evidence is null || evidence.TenantId != request.TenantId || evidence.GenerationId is null || evidence.ChunkIndex is null)
                    throw new ArgumentException("invalid_evidence");
                items.Add(new(sku.Trim(), quantity, reference));
            }
        }
        if (items.Select(i => i.ProductCode).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count) throw new ArgumentException("duplicate_product");
        long? quoteRevision = value.TryGetProperty("quoteRevision", out var quote) && quote.ValueKind != JsonValueKind.Null ? quote.GetInt64() : null;
        var fingerprint = String(value, "quoteFingerprint"); var order = String(value, "orderCode");
        if (kind != SalesActionKind.RequestCheckout && (quoteRevision is not null || fingerprint is not null) || kind != SalesActionKind.ReportPayment && order is not null ||
            kind is SalesActionKind.Escalate or SalesActionKind.ReportPayment && (items.Count > 0 || customer != new SalesCustomerPatch())) throw new ArgumentException("invalid_action_fields");
        return (text, new(kind, source, revision, customer, items, quoteRevision, fingerprint, order));
    }

    private static string? String(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl)) throw new ArgumentException("invalid_field");
        return text;
    }

    private static void Fields(JsonElement element, params string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new ArgumentException("invalid_object");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!allowed.Contains(property.Name, StringComparer.Ordinal) || !seen.Add(property.Name)) throw new ArgumentException("invalid_field");
    }
}
