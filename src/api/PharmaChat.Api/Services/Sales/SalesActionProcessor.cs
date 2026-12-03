using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Jobs;
using PharmaChat.Domain.Orders;

namespace PharmaChat.Api.Services.Sales;

public sealed record CheckoutValidation(Guid CartId, long CartRevision, string Fingerprint, Guid SourceMessageId, long ModeRevision, string PayloadHash);
public sealed record SalesActionOutcome(ChatAgentReply Reply, bool Replayed = false, ConversationCart? Quote = null, CheckoutValidation? Validation = null);

public sealed class SalesActionProcessor(AppDbContext db)
{
    public const string WaitText = "Để Huyền kiểm tra lại thông tin này cho anh/chị nhé.";
    public async Task<SalesActionOutcome> ProcessAsync(BackgroundJob job, Message inbound, ChatAgentReply reply, CancellationToken ct)
    {
        ChatAgentReply Reject(string code) => reply with { Text = WaitText, Blocked = true, Escalate = true, BlockReason = code, SalesAction = null };
        if (reply.SalesAction is not { } action)
            return new(SalesEnvelope.HasUnsupportedSuccessClaim(reply.Text) ? Reject("unsupported_commerce_claim") : reply);
        if (reply.Blocked || reply.Escalate || action.SourceMessageId != inbound.Id || inbound.TenantId != job.TenantId ||
            inbound.ConversationId != job.ConversationId || inbound.Direction != "in" || !Enum.IsDefined(action.Kind) || action.ExpectedCartRevision < 0)
            return new(Reject("invalid_sales_action"));
        if (action.Kind == SalesActionKind.ReportPayment)
        {
            if (action.Items.Count != 0 || action.Customer != new SalesCustomerPatch() || action.QuoteRevision is not null || action.QuoteFingerprint is not null)
                return new(Reject("invalid_sales_action"));
            var reportHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { action.Kind, action.SourceMessageId, action.OrderCode })))).ToLowerInvariant();
            var previous = await db.SalesActionReceipts.SingleOrDefaultAsync(r => r.ConversationId == inbound.ConversationId && r.SourceMessageId == inbound.Id && r.ActionIndex == 0, ct);
            if (previous is not null) return previous.PayloadHash == reportHash ? new(reply with { Text = previous.EffectiveText }, true) : new(Reject("sales_action_conflict"));
            try {
                var orders = new Orders.OrderService(db);
                var order = await orders.ResolveReportAsync(inbound.ConversationId, inbound.Id, action.OrderCode, ct);
                await orders.ReportPaymentAsync(order.Id, inbound.Id, null, ct);
                var text = $"Huyền đã ghi nhận lời mình báo thanh toán cho đơn {order.Code}. {Orders.OrderService.Disclaimer}.";
                db.SalesActionReceipts.Add(new() { TenantId = job.TenantId, ConversationId = inbound.ConversationId, SourceMessageId = inbound.Id, PayloadHash = reportHash,
                    ResultRevision = 0, OrderId = order.Id, Outcome = "customer_reported_paid", EffectiveText = text, CreatedAt = DateTimeOffset.UtcNow });
                return new(reply with { Text = text, SalesAction = null });
            } catch (Orders.OrderValidationException ex) { return new(Reject(ex.Message)); }
        }
        if (action.Kind is not (SalesActionKind.UpdateCart or SalesActionKind.RequestCheckout)) return new(Reject("sales_escalated"));
        if (action.Kind != SalesActionKind.RequestCheckout && (action.QuoteRevision is not null || action.QuoteFingerprint is not null) || action.OrderCode is not null)
            return new(Reject("invalid_sales_action"));
        var items = new List<CartItemUpdate>();
        foreach (var item in action.Items)
        {
            var evidence = reply.Citations.Where(c => c.EvidenceRef == item.EvidenceRef).ToArray();
            if (evidence.Length != 1 || string.IsNullOrWhiteSpace(item.EvidenceRef)) return new(Reject("invalid_evidence"));
            items.Add(new(item.ProductCode, item.Quantity, evidence[0]));
        }
        var cartPayload = new { action.Kind, action.ExpectedCartRevision,
            Customer = new { RecipientName = action.Customer.RecipientName?.Trim(), Phone = action.Customer.Phone?.Trim(), Address = action.Customer.Address?.Trim() },
            Items = items.OrderBy(i => i.ProductCode.Trim(), StringComparer.OrdinalIgnoreCase).Select(i => new {
                ProductCode = i.ProductCode.Trim().ToUpperInvariant(), i.Quantity, VersionId = Guid.TryParse(i.Evidence.KbVersionId, out var version) ? version : Guid.Empty, i.Evidence.ModuleCode,
                i.Evidence.TenantId, i.Evidence.GenerationId, i.Evidence.ChunkIndex, i.Evidence.Snippet }) };
        // Keep accepted B UpdateCart receipts replayable after the additive C upgrade.
        var payload = action.Kind == SalesActionKind.RequestCheckout
            ? JsonSerializer.Serialize(new { Cart = cartPayload, action.QuoteRevision, action.QuoteFingerprint }) : JsonSerializer.Serialize(cartPayload);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        var receipt = await db.SalesActionReceipts.SingleOrDefaultAsync(r => r.ConversationId == inbound.ConversationId && r.SourceMessageId == inbound.Id && r.ActionIndex == 0, ct);
        if (receipt is not null)
            return receipt.PayloadHash == hash ? new(reply with { Text = receipt.EffectiveText }, true) : new(Reject("sales_action_conflict"));
        if (action.Kind == SalesActionKind.RequestCheckout && action.Items.Count == 0 && action.Customer == new SalesCustomerPatch())
        {
            var existing = await db.Orders.SingleOrDefaultAsync(o => o.ConversationId == inbound.ConversationId && o.CheckoutCartRevision == action.ExpectedCartRevision, ct);
            if (existing is not null) {
                db.SalesActionReceipts.Add(new() { TenantId = job.TenantId, ConversationId = inbound.ConversationId, SourceMessageId = inbound.Id,
                    PayloadHash = hash, ResultRevision = existing.CheckoutCartRevision, Outcome = "ordered", OrderId = existing.Id,
                    EffectiveText = $"Đơn hàng {existing.Code}. QR chưa sẵn sàng.", CreatedAt = DateTimeOffset.UtcNow });
                return new(reply, true);
            }
        }
        try
        {
            var current = await db.ConversationCarts.Include(c => c.Items).SingleOrDefaultAsync(c => c.ConversationId == inbound.ConversationId, ct);
            var nextQuoteRevision = action.Kind == SalesActionKind.RequestCheckout ? checked((current?.QuoteRevision ?? 0) + 1) : 0;
            var content = inbound.Content.Trim().TrimEnd('.', '!').ToLowerInvariant();
            var confirmation = content is "đồng ý" or "tôi đồng ý" or "mình đồng ý" or "chốt" or "xác nhận" or "ok" or "đồng ý thanh toán";
            var checkoutIntent = content is "thanh toán" or "tôi muốn thanh toán" or "mình muốn thanh toán" or "cho tôi thanh toán" or "cho mình thanh toán" or "chốt đơn";
            if (action.Kind == SalesActionKind.RequestCheckout && !checkoutIntent && !(confirmation && current?.QuoteFingerprint is not null))
                return new(Reject("checkout_intent_unclear"));
            var cart = await new CartService(db).UpdateAsync(job.TenantId, inbound.ConversationId, action.ExpectedCartRevision,
                new(action.Customer.RecipientName, action.Customer.Phone, action.Customer.Address), items, ct,
                checkout: action.Kind == SalesActionKind.RequestCheckout, checkoutEvidence: reply.Citations);
            if (action.Kind == SalesActionKind.RequestCheckout)
            {
                var mode = (await db.Conversations.SingleAsync(c => c.Id == inbound.ConversationId, ct)).ModeRevision;
                var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {
                    cart.RecipientName, cart.Phone, cart.Address, Items = cart.Items.OrderBy(i => i.NormalizedCode).Select(i => new {
                        i.ProductCode, i.Name, i.Unit, i.Quantity, i.PriceVnd, i.ModuleId, i.VersionId, i.GenerationId, i.ContentHash, i.ChunkHash, i.RowHash }),
                    cart.FeePolicyJson, cart.FeeVnd, cart.DiscountVnd, cart.QuotedTotalVnd })))).ToLowerInvariant();
                if (cart.QuoteFingerprint != fingerprint || cart.QuoteCartRevision != cart.Revision || cart.QuoteModeRevision != mode)
                {
                    cart.QuoteRevision = nextQuoteRevision; cart.QuoteFingerprint = fingerprint;
                    cart.QuoteCartRevision = cart.Revision; cart.QuoteModeRevision = mode;
                    cart.QuoteMessageId = null; cart.QuoteSentInboundFloor = null; cart.CheckState = "needs_confirmation"; cart.CheckReason = null;
                    var quoteText = "Huyền gửi mình giỏ tư vấn đã kiểm tra:\n" + string.Join("\n", cart.Items.OrderBy(i => i.NormalizedCode).Select(i =>
                        $"{i.ProductCode} - {i.Name}: {i.Quantity} {i.Unit} × {i.PriceVnd} = {checked(i.PriceVnd * i.Quantity)} VND")) +
                        $"\nTạm tính sản phẩm: {cart.Items.Sum(i => checked(i.PriceVnd * i.Quantity))} VND. Phí: {cart.FeeVnd} VND; giảm giá: {cart.DiscountVnd} VND. Tổng: {cart.QuotedTotalVnd} VND.\nMình đồng ý với sản phẩm, số lượng và tổng này để Huyền kiểm tra bước tiếp theo nhé?";
                    Record(cart, "quoted", quoteText);
                    return new(reply with { Text = quoteText }, Quote: cart);
                }
                var sent = cart.QuoteMessageId.HasValue && await db.Messages.AnyAsync(m => m.Id == cart.QuoteMessageId && m.ConversationId == inbound.ConversationId && m.DeliveryStatus == "sent", ct);
                if (!confirmation || !sent || cart.QuoteSentInboundFloor is null || inbound.Sequence <= cart.QuoteSentInboundFloor ||
                    action.QuoteRevision != cart.QuoteRevision || action.QuoteFingerprint != cart.QuoteFingerprint)
                {
                    cart.CheckState = "needs_confirmation"; cart.CheckReason = "quote_consent_required";
                    Record(cart, "pending", WaitText);
                    return new(reply with { Text = WaitText, SalesAction = null });
                }
                cart.CheckState = "checkout_checked"; cart.CheckReason = null;
                const string checkedText = "Huyền đã kiểm tra giỏ tư vấn theo thông tin mình vừa xác nhận. Huyền đang kiểm tra bước tiếp theo cho mình nhé.";
                return new(reply with { Text = checkedText }, Validation: new(cart.Id, cart.Revision, fingerprint, inbound.Id, mode, hash));
            }
            var text = "Huyền đã ghi nhận thông tin của mình." + (cart.RecipientName is null ? " Mình cho Huyền tên người nhận nhé." :
                cart.Phone is null ? " Mình cho Huyền số điện thoại nhận hàng nhé." : cart.Address is null ? " Mình cho Huyền địa chỉ nhận hàng nhé." :
                cart.Items.Count == 0 ? " Mình muốn chọn sản phẩm nào và số lượng bao nhiêu ạ?" : " Huyền đang kiểm tra giỏ hàng cho mình nhé.");
            Record(cart, "applied", text);
            return new(reply with { Text = text });
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException)
        {
            // CartService validates the entire proposed snapshot before changing tracked entities.
            var reason = ex is ArgumentException argument ? argument.Message : "invalid_cart_total";
            if (action.Kind == SalesActionKind.RequestCheckout)
            {
                var cart = await db.ConversationCarts.SingleOrDefaultAsync(c => c.ConversationId == inbound.ConversationId, ct);
                if (cart is not null && reason != "cart_revision_conflict")
                {
                    cart.CheckState = reason == "needs_customer_info" ? "needs_customer_info" : "needs_staff_review";
                    cart.CheckReason = reason; cart.QuoteFingerprint = null; cart.QuoteMessageId = null; cart.QuoteSentInboundFloor = null;
                    cart.QuoteCartRevision = null; cart.QuoteModeRevision = null;
                    cart.FeePolicyJson = null; cart.FeeVnd = null; cart.DiscountVnd = null; cart.QuotedTotalVnd = null;
                }
            }
            return new(Reject(reason));
        }
        void Record(ConversationCart cart, string outcome, string text) => db.SalesActionReceipts.Add(new() {
            TenantId = job.TenantId, ConversationId = inbound.ConversationId, SourceMessageId = inbound.Id, PayloadHash = hash,
            ResultRevision = cart.Revision, Outcome = outcome, EffectiveText = text, CreatedAt = DateTimeOffset.UtcNow });
    }
}
