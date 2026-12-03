using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Api.Services.Sales;
using PharmaChat.Domain.Audit;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Notifications;
using PharmaChat.Domain.Orders;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Services.Orders;

public sealed class OrderValidationException(string code) : Exception(code);

public sealed class OrderService(AppDbContext db)
{
    public const string Disclaimer = "Chưa xác minh giao dịch ngân hàng";
    private void RequireTransaction()
    {
        if (db.ModelTenantId == Guid.Empty || db.Database.CurrentTransaction is null || !db.Database.IsSqlServer())
            throw new InvalidOperationException("Orders require the caller's tenant SQL transaction and conversation lock.");
    }

    // Only the current fenced checkout validator supplies this proof; no receipt grants checkout authority.
    public async Task<Order> CheckoutAsync(Guid conversationId, CheckoutValidation validation, CancellationToken ct)
    {
        RequireTransaction();
        var conv = await db.Conversations.SingleAsync(c => c.Id == conversationId, ct);
        if (conv.ReplyMode != "ai" || conv.ModeRevision != validation.ModeRevision) throw new OrderValidationException("mode_changed");
        var existing = await db.Orders.SingleOrDefaultAsync(o => o.ConversationId == conversationId && o.CheckoutCartRevision == validation.CartRevision, ct);
        if (existing is not null) return existing;
        var inbound = await db.Messages.SingleAsync(m => m.Id == validation.SourceMessageId, ct);
        var cart = await new CartService(db).UpdateAsync(conv.TenantId, conv.Id, validation.CartRevision, new(), [], ct, checkout: true);
        if (cart.Id != validation.CartId || cart.QuoteFingerprint != validation.Fingerprint || cart.QuoteCartRevision != cart.Revision ||
            cart.QuoteModeRevision != conv.ModeRevision || cart.QuoteSentInboundFloor is null || inbound.Sequence <= cart.QuoteSentInboundFloor ||
            inbound.ConversationId != conv.Id || inbound.Direction != "in" || inbound.SenderType != "contact" ||
            !await db.Messages.AnyAsync(m => m.Id == cart.QuoteMessageId && m.ConversationId == conv.Id && m.DeliveryStatus == "sent", ct))
            throw new OrderValidationException("quote_consent_required");
        var bank = await db.BankSettings.FromSqlInterpolated($"SELECT * FROM bank_settings WITH(HOLDLOCK) WHERE tenant_id={conv.TenantId}").SingleOrDefaultAsync(ct);
        if (bank is null || BankSettings.Validate(bank.BankBin, bank.BankName, bank.AccountNumber, bank.AccountName) is not null)
            throw new OrderValidationException("bank_unavailable");
        long subtotal = 0; foreach (var item in cart.Items) subtotal = checked(subtotal + checked(item.Quantity * item.PriceVnd));
        var total = checked(checked(subtotal + cart.FeeVnd!.Value) - cart.DiscountVnd!.Value);
        if (total <= 0 || total != cart.QuotedTotalVnd) throw new OrderValidationException("invalid_cart_total");
        var code = OrderCode.New();
        var payment = new PaymentInstructionSnapshot(code, Amount(total), bank.BankBin, bank.BankName, bank.AccountNumber, bank.AccountName, code);
        var text = $"Đơn hàng {code}\n" + string.Join("\n", cart.Items.OrderBy(i => i.NormalizedCode).Select(i => $"{i.ProductCode} - {i.Name}: {i.Quantity} {i.Unit}")) +
            $"\nNgân hàng: {payment.BankName}\nSố tài khoản: {payment.AccountNumber}\nChủ tài khoản: {payment.AccountName}\nSố tiền: {payment.AmountVnd} VND\nNội dung chuyển khoản: {code}\nQR chưa sẵn sàng; mình dùng thông tin chuyển khoản trên nhé.";
        if (!payment.IsValid() || text.Length > 2000) throw new OrderValidationException("payment_text_too_large");
        // No validation catches below: any failure after staging rolls back the whole caller transaction.
        var message = Message.Create(conv.Id, conv.TenantId, "out", "agent", text); message.SetReplyTo(inbound.Sequence);
        var order = new Order { TenantId = conv.TenantId, ConversationId = conv.Id, SourceMessageId = inbound.Id,
            CheckoutCartRevision = cart.Revision, Code = code, SubtotalVnd = subtotal, FeeVnd = cart.FeeVnd.Value,
            DiscountVnd = cart.DiscountVnd.Value, TotalVnd = total, CreatedAt = DateTimeOffset.UtcNow, InstructionMessageId = message.Id,
            SnapshotJson = JsonSerializer.Serialize(new OrderSnapshot(cart.RecipientName!, cart.Phone!, cart.Address!, cart.FeePolicyJson!, payment, cart.UpdatedAt)) };
        message.SetMetadata(JsonSerializer.Serialize(new { payment, orderId = order.Id }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        db.Messages.Add(message); await db.SaveChangesAsync(ct);
        order.CreatedSequence = message.Sequence; db.Orders.Add(order);
        db.OrderItems.AddRange(cart.Items.Select(i => new OrderItem { TenantId = conv.TenantId, OrderId = order.Id, SnapshotJson = JsonSerializer.Serialize(i) }));
        db.OrderEvents.Add(new() { TenantId = conv.TenantId, ConversationId = conv.Id, OrderId = order.Id, Kind = "awaiting_payment", SourceMessageId = inbound.Id, CreatedAt = order.CreatedAt });
        db.AuditLogs.Add(new() { Id = Guid.NewGuid(), TenantId = conv.TenantId, ActorType = "agent", Action = "order.created", TargetId = order.Id, CorrelationId = inbound.Id, CreatedAt = order.CreatedAt });
        new OutboundPublisher(new SqlJobStore(db, TimeProvider.System)).Enqueue(conv, message);
        db.SalesActionReceipts.Add(new() { TenantId = conv.TenantId, ConversationId = conv.Id, SourceMessageId = inbound.Id, PayloadHash = validation.PayloadHash,
            ResultRevision = cart.Revision, Outcome = "ordered", OrderId = order.Id, EffectiveText = text, CreatedAt = order.CreatedAt });
        conv.SetLastMessage(message.SentAt);
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<Order> ResolveReportAsync(Guid conversationId, Guid sourceMessageId, string? proposedCode, CancellationToken ct)
    {
        RequireTransaction();
        var source = await db.Messages.SingleOrDefaultAsync(m => m.Id == sourceMessageId && m.ConversationId == conversationId, ct);
        if (source is null || source.Direction != "in" || source.SenderType != "contact" || source.ContentType != "text" || !IsPaymentClaim(source.Content))
            throw new OrderValidationException("payment_evidence_unclear");
        var codes = Regex.Matches(source.Content.ToUpperInvariant(), @"\bPC[0-9A-Z]+\b").Select(m => m.Value).Distinct().ToArray();
        if (codes.Length > 1 || proposedCode is not null && (codes.Length != 1 || codes[0] != proposedCode))
            throw new OrderValidationException("payment_order_mismatch");
        var eligible = db.Orders.Where(o => o.ConversationId == conversationId && o.CreatedSequence < source.Sequence);
        if (codes.Length == 1) eligible = eligible.Where(o => o.Code == codes[0]);
        else eligible = eligible.Where(o => o.ReportedSequence == null || o.ReportedSequence > source.Sequence);
        var candidates = await eligible.Take(2).ToListAsync(ct);
        if (candidates.Count != 1) throw new OrderValidationException("payment_order_ambiguous");
        return candidates[0];
    }

    public async Task<Order> ReportPaymentAsync(Guid orderId, Guid sourceMessageId, Guid? actorId, CancellationToken ct)
    {
        RequireTransaction();
        var target = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId, ct) ?? throw new OrderValidationException("order_unavailable");
        var resolved = await ResolveReportAsync(target.ConversationId, sourceMessageId, null, ct);
        if (resolved.Id != target.Id) throw new OrderValidationException("payment_order_mismatch");
        if (target.PaymentStatus == "customer_reported_paid") return target;
        var now = DateTimeOffset.UtcNow;
        var ev = new OrderEvent { TenantId = target.TenantId, ConversationId = target.ConversationId, OrderId = target.Id,
            Kind = "customer_reported_paid", SourceMessageId = sourceMessageId, ActorId = actorId, CreatedAt = now };
        db.OrderEvents.Add(ev); await db.SaveChangesAsync(ct);
        target.PaymentStatus = "customer_reported_paid"; target.ReportSourceMessageId = sourceMessageId;
        target.ReportActorId = actorId; target.ReportedAt = now; target.ReportedSequence = ev.Sequence;
        db.Notifications.Add(new Notification { Id = Guid.NewGuid(), TenantId = target.TenantId, ConversationId = target.ConversationId,
            OrderId = target.Id, EventKey = "order:reported:" + target.Id, Title = "Có đơn hàng khách báo đã thanh toán",
            Body = $"{target.Code} · {Amount(target.TotalVnd)} VND. {Disclaimer}.", CreatedAt = now });
        db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), TenantId = target.TenantId, ActorId = actorId, ActorType = actorId.HasValue ? "staff" : "agent",
            Action = "order.customer_reported_paid", TargetId = target.Id, CorrelationId = sourceMessageId, CreatedAt = now });
        return target;
    }

    public static bool IsPaymentClaim(string content)
    {
        var text = VietnameseNormalizer.Normalize(content).ToLowerInvariant().Trim();
        if (text.Length > 2000 || text.IndexOfAny(['?', '"', '“', '”', '>', '\n']) >= 0 ||
            Regex.IsMatch(text, @"\b(chua|khong|se|sap|neu|khi|dinh|du kien|bao gio|chung nao|co phai|duoc chua|hay|hoac|nhung|truoc|sau|vi du|noi|nhan|trich|hoi)\b")) return false;
        return Regex.IsMatch(text, @"^(?:(?:toi|minh|em|anh|chi) )?(?:da (?:chuyen(?: khoan| tien)?|thanh toan|tra tien)|(?:chuyen(?: khoan| tien)?|thanh toan|tra tien) (?:xong|roi))(?: (?:cho )?(?:don(?: hang)? )?pc[0-9a-z]+)?(?: (?:xong|roi))?(?: (?:nhe|nha|a))?[.!]*$");
    }
    public static string Amount(long value) => value.ToString(CultureInfo.InvariantCulture);
}
