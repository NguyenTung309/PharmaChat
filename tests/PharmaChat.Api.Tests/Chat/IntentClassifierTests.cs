using FluentAssertions;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Tests.Chat;

public class IntentClassifierTests
{
    private readonly IntentClassifier _classifier = new();

    [Theory]
    [InlineData("Boganic Premium co tac dung gi?", "product_inquiry")]
    [InlineData("San pham nay tot cho men gan khong?", "product_inquiry")]
    [InlineData("Thuoc bo gan co ban khong?", "product_inquiry")]
    public void Classify_ProductInquiry_ShouldReturnCorrectIntent(string input, string expected)
    {
        var result = _classifier.Classify(input);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("Gia bao nhieu?", "price_inquiry")]
    [InlineData("Gia ca bao nhieu?", "price_inquiry")]
    [InlineData("Co khuyen mai khong?", "price_inquiry")]
    public void Classify_PriceInquiry_ShouldReturnCorrectIntent(string input, string expected)
    {
        var result = _classifier.Classify(input);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("Em bi dau bung", "symptom")]
    [InlineData("Em bi met moi", "symptom")]
    [InlineData("Em bi huyet ap cao", "symptom")]
    public void Classify_Symptom_ShouldReturnCorrectIntent(string input, string expected)
    {
        var result = _classifier.Classify(input);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("Xin chao", "general")]
    [InlineData("Hello", "general")]
    [InlineData("Cam on ban", "general")]
    public void Classify_General_ShouldReturnCorrectIntent(string input, string expected)
    {
        var result = _classifier.Classify(input);
        result.Should().Be(expected);
    }

    // Diacritics normalization — keywords are stored without marks, so input with
    // dấu ("đau ngực", "sản phẩm") must normalize to same form and still match.

    [Theory]
    [InlineData("Sản phẩm nào tốt cho gan?", "product_inquiry")]
    [InlineData("Công dụng của Boganic thế nào?", "product_inquiry")]
    [InlineData("Thuốc bổ gan có bán không?", "product_inquiry")]
    public void Classify_Diacritics_ProductInquiry_ShouldMatch(string input, string expected)
    {
        var result = _classifier.Classify(input);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("Đau bụng quá", "symptom")]
    [InlineData("Bị đau đầu mấy hôm rồi", "symptom")]
    [InlineData("Khó thở cả đêm", "symptom")]
    [InlineData("Sốt cao, buồn nôn", "symptom")]
    public void Classify_Diacritics_Symptom_ShouldMatch(string input, string expected)
    {
        var result = _classifier.Classify(input);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("Giá bao nhiêu?", "price_inquiry")]
    [InlineData("Khuyến mãi đợt này thế nào?", "price_inquiry")]
    public void Classify_Diacritics_PriceInquiry_ShouldMatch(string input, string expected)
    {
        var result = _classifier.Classify(input);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("Xin chào", "general")]
    [InlineData("Cảm ơn bạn", "general")]
    public void Classify_Diacritics_General_ShouldMatch(string input, string expected)
    {
        var result = _classifier.Classify(input);
        result.Should().Be(expected);
    }
}
