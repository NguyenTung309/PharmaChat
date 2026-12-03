using PharmaChat.Api.Services;
using PharmaChat.Domain.Conversations;

internal static partial class PaymentChecks
{
    private static int passed;
    private static readonly Guid Tenant = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static async Task Main(string[] args)
    {
        ClaimsChecks();
        if (args.Contains("--claims-only")) { Console.WriteLine($"PASS {passed} claim checks"); return; }
        foreach (var metadata in new[] { "{", "[]", "null", "{\"senderDisplayName\":123}" })
        {
            var message = Message.Create(Guid.NewGuid(), Tenant, "out", "agent", "Tin cũ");
            message.SetMetadata(metadata);
            try { Check(ChatService.ToMessageResponse(message).Content == "Tin cũ", "Malformed metadata cannot break the thread"); }
            catch (Exception ex) { throw new Exception("FAIL malformed metadata must not break a thread", ex); }
        }
        await SqlChecks();
        await UpgradeChecks();
        await SenderChecks();
        await OrderChecks();
        await HttpChecks(args.Contains("--serve"));
        Console.WriteLine($"PASS {passed} checks");
    }
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL " + name);
        passed++;
    }
    private static void Reject(Action action, string name)
    {
        try { action(); } catch (ArgumentException) { passed++; return; }
        throw new Exception("FAIL " + name);
    }
}
