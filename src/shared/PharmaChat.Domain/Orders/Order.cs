using System.Numerics;
using System.Security.Cryptography;
using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.Orders;

public sealed class Order : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid SourceMessageId { get; set; }
    public long CheckoutCartRevision { get; set; }
    public string Code { get; set; } = "";
    public string SnapshotJson { get; set; } = "";
    public long SubtotalVnd { get; set; }
    public long FeeVnd { get; set; }
    public long DiscountVnd { get; set; }
    public long TotalVnd { get; set; }
    public Guid InstructionMessageId { get; set; }
    public long CreatedSequence { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string PaymentStatus { get; set; } = "awaiting_payment";
    public Guid? ReportSourceMessageId { get; set; }
    public Guid? ReportActorId { get; set; }
    public DateTimeOffset? ReportedAt { get; set; }
    public long? ReportedSequence { get; set; }
}

public sealed record OrderSnapshot(string RecipientName, string Phone, string Address, string FeePolicyJson,
    PaymentInstructionSnapshot Payment, DateTimeOffset QuotedAt);

public sealed class OrderItem : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid OrderId { get; set; }
    // Complete validated product, stock and source identity at checkout; never refreshed from KB.
    public string SnapshotJson { get; set; } = "";
}

public sealed class OrderEvent : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid OrderId { get; set; }
    public string Kind { get; set; } = "";
    public Guid SourceMessageId { get; set; }
    public Guid? ActorId { get; set; }
    public long Sequence { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public static class OrderCode
{
    public static string New()
    {
        var bytes = RandomNumberGenerator.GetBytes(16);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        for (var i = 5; i >= 0; i--) { bytes[i] = (byte)timestamp; timestamp >>= 8; }
        return Encode(bytes);
    }
    public static string Encode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 16) throw new ArgumentException("ULID requires 128 bits.");
        const string alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        var value = new BigInteger(bytes, isUnsigned: true, isBigEndian: true);
        Span<char> code = stackalloc char[28]; code[0] = 'P'; code[1] = 'C';
        for (var i = 27; i >= 2; i--) { code[i] = alphabet[(int)(value & 31)]; value >>= 5; }
        return new string(code);
    }
}
