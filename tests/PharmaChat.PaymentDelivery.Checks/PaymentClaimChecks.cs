using System.Text.Json;
using PharmaChat.Api.Services.Orders;
using PharmaChat.Agents.Core.Chat;
using SalesProtoMapping = PharmaChat.AgentService.SalesProtoMapping;

internal static partial class PaymentChecks
{
    private static void ClaimsChecks()
    {
        foreach (var text in new[] { "chưa chuyển", "tôi chưa chuyển khoản", "sẽ chuyển khoản", "tôi đã chuyển chưa?", "nếu đã chuyển khoản thì sao", "bạn đã chuyển khoản", "tôi đã chuyển khoản một phần", "tôi đã chuyển khoản cho đơn khác", "\"tôi đã chuyển khoản\"", "họ nói tôi đã thanh toán", "tôi đã chuyển khoản nhưng ngân hàng trả lại", "tôi không nói tôi đã thanh toán", "tôi đã chuyển khoản hay chưa" })
            Check(!OrderService.IsPaymentClaim(text), "Reject unsafe payment claim: " + text);
        foreach (var text in new[] { "Tôi đã chuyển khoản", "mình đã thanh toán rồi nhé", "đã chuyển tiền", "em chuyển khoản xong", "Tôi đã thanh toán đơn " + Snapshot.OrderCode })
            Check(OrderService.IsPaymentClaim(text), "Accept explicit self payment claim: " + text);
        var source = Guid.NewGuid(); var request = new ChatAgentRequest(Tenant, Guid.NewGuid(), null, "tôi đã chuyển khoản", [], MessageId: source);
        var json = JsonSerializer.Serialize(new { text = "đang kiểm tra", salesAction = new { kind = "ReportPayment", sourceMessageId = source, expectedCartRevision = 0, orderCode = Snapshot.OrderCode } });
        var action = SalesEnvelope.Parse(json, request, []).Action!;
        Check(action.Kind == SalesActionKind.ReportPayment && action.OrderCode == Snapshot.OrderCode, "Report parser does not require cart");
        var roundtrip = SalesProtoMapping.FromProto(SalesProtoMapping.ToProto(action));
        Check(roundtrip == action with { Items = roundtrip!.Items }, "Report source/code/revision survives native proto roundtrip");
        Check(SalesEnvelope.HasUnsupportedSuccessClaim("Tôi đã tạo đơn thành công") && SalesEnvelope.HasUnsupportedSuccessClaim("đã thanh toán"), "No-action false success guard stays active");
    }
}
