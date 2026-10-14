namespace PharmaChat.Agents.Core.Llm;

public sealed class LlmOptions
{
    public const string SectionName = "Llm";

    public string Provider { get; set; } = "vilao";
    public string Model { get; set; } = "occ/claude-fable-5-1";
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.vilao.ai/v1";

    /// <summary>USD charged per input token.</summary>
    public decimal InputCostPerToken { get; set; } = 0.0000105m;

    /// <summary>USD charged per output token.</summary>
    public decimal OutputCostPerToken { get; set; } = 0.0000525m;
}
