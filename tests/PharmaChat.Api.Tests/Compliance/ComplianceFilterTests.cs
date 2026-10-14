using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Agents.Core.Compliance;

namespace PharmaChat.Api.Tests.Compliance;

public class ComplianceFilterTests
{
    private readonly ComplianceFilter _filter;

    public ComplianceFilterTests()
    {
        _filter = new ComplianceFilter(Substitute.For<ILogger<ComplianceFilter>>());
    }

    [Fact]
    public void CheckUserInput_Greeting_ShouldAllow()
    {
        var result = _filter.CheckUserInput("Xin chao");
        result.Status.Should().Be(ComplianceStatus.Allowed);
    }

    [Fact]
    public void CheckUserInput_ProductQuestion_ShouldAllow()
    {
        var result = _filter.CheckUserInput("Boganic Premium co tac dung gi?");
        result.Status.Should().Be(ComplianceStatus.Allowed);
    }

    [Fact]
    public void CheckUserInput_PrescriptionDrug_ShouldBlock()
    {
        var result = _filter.CheckUserInput("Toi can mua thuoc ke don");
        result.Status.Should().Be(ComplianceStatus.Blocked);
        result.RuleCode.Should().Be("RX_BLOCKED");
        result.ModifiedText.Should().Contain("lien he bac si");
    }

    [Fact]
    public void CheckUserInput_SevereSymptom_ShouldEscalate()
    {
        var result = _filter.CheckUserInput("Toi bi dau nguc qua");
        result.Status.Should().Be(ComplianceStatus.Escalated);
        result.RuleCode.Should().Be("SEVERITY_ESCALATED");
        result.ModifiedText.Should().Contain("lien he bac si ngay");
    }

    [Fact]
    public void CheckUserInput_WhitelistPhrase_ShouldAllow()
    {
        var result = _filter.CheckUserInput("San pham nay khong tac dung phu");
        result.Status.Should().Be(ComplianceStatus.Allowed);
    }

    [Fact]
    public void CheckUserInput_Empty_ShouldAllow()
    {
        var result = _filter.CheckUserInput("");
        result.Status.Should().Be(ComplianceStatus.Allowed);
    }

    [Fact]
    public void CheckAiResponse_ProductInquiry_NoDisclaimer_ShouldInject()
    {
        var result = _filter.CheckAiResponse("Boganic Premium ho tro men gan tot", "product_inquiry");
        result.RuleCode.Should().Be("DISCLAIMER_REQUIRED");
        result.ModifiedText.Should().Contain("Tham khao y kien bac si");
    }

    [Fact]
    public void CheckAiResponse_ProductInquiry_HasDisclaimer_ShouldNotDuplicate()
    {
        var reply = "Boganic Premium ho tro men gan. Tham khao y kien bac si truoc khi dung.";
        var result = _filter.CheckAiResponse(reply, "product_inquiry");
        result.RuleCode.Should().BeNull();
        result.ModifiedText.Should().Be(reply);
    }

    [Fact]
    public void CheckAiResponse_General_ShouldNotInjectDisclaimer()
    {
        var result = _filter.CheckAiResponse("Xin chao ban, ban can gi?", "general");
        result.RuleCode.Should().BeNull();
        result.ModifiedText.Should().NotContain("Tham khao y kien bac si");
    }

    [Fact]
    public void CheckAiResponse_CureClaim_ShouldBlock()
    {
        var result = _filter.CheckAiResponse("San pham nay dam bao chua benh gan", "product_inquiry");
        result.Status.Should().Be(ComplianceStatus.Blocked);
        result.RuleCode.Should().Be("CURE_CLAIM_BLOCKED");
    }

    [Fact]
    public void CheckAiResponse_PriceInquiry_NoDisclaimer_ShouldInject()
    {
        var result = _filter.CheckAiResponse("Gia la 250k", "price_inquiry");
        result.RuleCode.Should().Be("DISCLAIMER_REQUIRED");
        result.ModifiedText.Should().Contain("Tham khao y kien bac si");
    }

    [Fact]
    public void CheckAiResponse_Symptom_NoDisclaimer_ShouldInject()
    {
        var result = _filter.CheckAiResponse("Ban nen dung san pham nay", "symptom");
        result.RuleCode.Should().Be("DISCLAIMER_REQUIRED");
        result.ModifiedText.Should().Contain("Tham khao y kien bac si");
    }

    [Fact]
    public void CheckAiResponse_CureClaimChuaKhoi_ShouldBlock()
    {
        var result = _filter.CheckAiResponse("San pham chua khoi benh hieu qua", "product_inquiry");
        result.Status.Should().Be(ComplianceStatus.Blocked);
        result.RuleCode.Should().Be("CURE_CLAIM_BLOCKED");
    }

    [Fact]
    public void CheckAiResponse_Empty_ShouldAllow()
    {
        var result = _filter.CheckAiResponse("", "product_inquiry");
        result.Status.Should().Be(ComplianceStatus.Allowed);
    }

    // --- Diacritics normalization ---

    [Theory]
    [InlineData("Tôi cần mua thuốc kê đơn", "RX_BLOCKED", ComplianceStatus.Blocked)]
    [InlineData("Có đơn thuốc không?", "RX_BLOCKED", ComplianceStatus.Blocked)]
    [InlineData("Cho tôi xin đơn thuốc", "RX_BLOCKED", ComplianceStatus.Blocked)]
    public void CheckUserInput_Diacritics_Rx_ShouldBlock(string input, string expectedRule, ComplianceStatus expectedStatus)
    {
        var result = _filter.CheckUserInput(input);
        result.Status.Should().Be(expectedStatus);
        result.RuleCode.Should().Be(expectedRule);
    }

    [Theory]
    [InlineData("Tôi bị đau ngực quá", "SEVERITY_ESCALATED", ComplianceStatus.Escalated)]
    [InlineData("Khó thở cả đêm nay", "SEVERITY_ESCALATED", ComplianceStatus.Escalated)]
    [InlineData("Mất tinh thần trầm trọng", "SEVERITY_ESCALATED", ComplianceStatus.Escalated)]
    public void CheckUserInput_Diacritics_Severity_ShouldEscalate(string input, string expectedRule, ComplianceStatus expectedStatus)
    {
        var result = _filter.CheckUserInput(input);
        result.Status.Should().Be(expectedStatus);
        result.RuleCode.Should().Be(expectedRule);
    }

    [Fact]
    public void CheckUserInput_Diacritics_Whitelist_ShouldAllow()
    {
        var result = _filter.CheckUserInput("Sản phẩm này không tác dụng phụ");
        result.Status.Should().Be(ComplianceStatus.Allowed);
    }

    [Fact]
    public void CheckAiResponse_Diacritics_CureClaim_ShouldBlock()
    {
        var result = _filter.CheckAiResponse("Sản phẩm này đảm bảo chữa bệnh gan hiệu quả", "product_inquiry");
        result.Status.Should().Be(ComplianceStatus.Blocked);
        result.RuleCode.Should().Be("CURE_CLAIM_BLOCKED");
    }

    [Theory]
    [InlineData("Amoxicillin 500mg mua được không?")]
    [InlineData("Tôi cần Metformin")]
    [InlineData("Bán Azithromycin không?")]
    public void CheckUserInput_RxDrugNames_ShouldBlock(string input)
    {
        var result = _filter.CheckUserInput(input);
        result.Status.Should().Be(ComplianceStatus.Blocked);
        result.RuleCode.Should().Be("RX_BLOCKED");
    }

    // Common words that must NOT trigger Rx (false-positive guard)
    [Theory]
    [InlineData("Boganic Premium có tốt cho gan không?")]
    [InlineData("Giá bao nhiêu tiền?")]
    [InlineData("Xin chào, tôi cần tư vấn")]
    public void CheckUserInput_NonRx_NormalInput_ShouldAllow(string input)
    {
        var result = _filter.CheckUserInput(input);
        result.Status.Should().Be(ComplianceStatus.Allowed);
    }
}
