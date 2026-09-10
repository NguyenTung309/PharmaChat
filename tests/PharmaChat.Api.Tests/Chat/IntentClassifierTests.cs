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
    [InlineData("San pham nay gia bao nhieu?", "price_inquiry")]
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
}
