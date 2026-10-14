using FluentAssertions;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Tests.Chat;

public class ToxicityFilterTests
{
    private readonly ToxicityFilter _filter = new();

    // --- Violent phrases: should be blocked ---

    [Theory]
    [InlineData("Mày chết đi")]
    [InlineData("Chết thật rồi")]
    [InlineData("Giết người")]
    [InlineData("Tự sát")]
    [InlineData("Tự tử")]
    public void Check_Violence_ShouldBlock(string input)
    {
        _filter.Check(input).IsBlocked.Should().BeTrue();
    }

    // --- Self-harm / death threats with diacritics ---

    [Theory]
    [InlineData("Tôi muốn tự sát")]
    [InlineData("Chết nhau luôn đi")]
    [InlineData("Nó giết hại con mèo")]
    public void Check_DiacriticsViolence_ShouldBlock(string input)
    {
        _filter.Check(input).IsBlocked.Should().BeTrue();
    }

    // --- Drug names (should be blocked) ---

    [Theory]
    [InlineData("Heroin rất mạnh")]
    [InlineData("Buôn lậu ma túy")]
    public void Check_DangerousDrugs_ShouldBlock(string input)
    {
        _filter.Check(input).IsBlocked.Should().BeTrue();
    }

    // --- Child exploitation / hate speech ---

    [Theory]
    [InlineData("Hiếp dâm trẻ em")]
    [InlineData("Lời lăng mạ dân tộc thiểu số")]
    public void Check_HateAndExploitation_ShouldBlock(string input)
    {
        _filter.Check(input).IsBlocked.Should().BeTrue();
    }

    // --- False-positive reduction: product questions with "độc hại" must NOT be blocked ---

    [Theory]
    [InlineData("Sản phẩm có độc hại không?")]
    [InlineData("Không độc hại phải không?")]
    [InlineData("Sản phẩm này độc hại à?")]
    public void Check_ProductHarmQuestion_ShouldNotBlock(string input)
    {
        _filter.Check(input).IsBlocked.Should().BeFalse();
    }

    // --- False-positive reduction: "chết máy", "chết cười", etc. ---

    [Theory]
    [InlineData("Máy tính đã chết máy")]
    [InlineData("Funny quá, chết cười")]
    public void Check_InnocentPhrases_ShouldNotBlock(string input)
    {
        _filter.Check(input).IsBlocked.Should().BeFalse();
    }

    // --- Normal chat ---

    [Theory]
    [InlineData("Xin chào")]
    [InlineData("Giá bao nhiêu tiền?")]
    [InlineData("Boganic có tốt cho gan không?")]
    public void Check_NormalChat_ShouldNotBlock(string input)
    {
        _filter.Check(input).IsBlocked.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Check_EmptyOrNull_ShouldNotBlock(string? input)
    {
        _filter.Check(input!).IsBlocked.Should().BeFalse();
    }
}
