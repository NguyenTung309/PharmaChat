using FluentAssertions;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Tests.Chat;

public class VietnameseNormalizerTests
{
    [Theory]
    [InlineData("Xin chào", "xin chao")]
    [InlineData("Sản phẩm tốt cho gan", "san pham tot cho gan")]
    [InlineData("Đau ngực quá", "dau nguc qua")]
    [InlineData("Thuốc kê đơn", "thuoc ke don")]
    [InlineData("Cảm ơn bạn", "cam on ban")]
    public void Normalize_DiacriticsText_ShouldStripMarks(string input, string expected)
    {
        VietnameseNormalizer.Normalize(input).Should().Be(expected);
    }

    [Fact]
    public void Normalize_AlreadyNormalized_ShouldPreserve()
    {
        VietnameseNormalizer.Normalize("xin chao ban").Should().Be("xin chao ban");
    }

    [Theory]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    public void Normalize_EmptyOrNull_ShouldReturnEmpty(string? input, string expected)
    {
        VietnameseNormalizer.Normalize(input!).Should().Be(expected);
    }

    [Fact]
    public void Normalize_ShouldLowercase()
    {
        VietnameseNormalizer.Normalize("Hello WORLD").Should().Be("hello world");
    }

    [Theory]
    [InlineData("Chết đi!", "chet di!")]
    [InlineData("GIẾT người", "giet nguoi")]
    [InlineData("Tự sát ngay", "tu sat ngay")]
    [InlineData("Độc hại", "doc hai")]
    public void Normalize_ToxicityPhrases_ShouldNormalizeCorrectly(string input, string expected)
    {
        VietnameseNormalizer.Normalize(input).Should().Be(expected);
    }

    [Fact]
    public void Normalize_ShouldCollapseMultipleSpaces()
    {
        VietnameseNormalizer.Normalize("xin   chao   ban").Should().Be("xin chao ban");
    }

    [Fact]
    public void Normalize_DongChar_ShouldMapToD()
    {
        // 'đ' does NOT decompose under NFD; must be handled manually
        VietnameseNormalizer.Normalize("Đà Nẵng").Should().Be("da nang");
        VietnameseNormalizer.Normalize("đường").Should().Be("duong");
    }
}
