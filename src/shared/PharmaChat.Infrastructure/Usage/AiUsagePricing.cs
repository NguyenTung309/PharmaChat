namespace PharmaChat.Infrastructure.Usage;

public static class AiUsagePricing
{
    public static decimal Calculate(long inputTokens, long outputTokens, decimal inputRate,
        decimal outputRate, long cachedInputTokens = 0, decimal? cachedInputRate = null)
    {
        if (inputTokens < 0 || outputTokens < 0 || cachedInputTokens < 0 || cachedInputTokens > inputTokens
            || inputRate < 0 || outputRate < 0 || cachedInputRate < 0)
            throw new ArgumentOutOfRangeException(nameof(inputTokens));
        var amount = checked((inputTokens - cachedInputTokens) * inputRate
            + cachedInputTokens * (cachedInputRate ?? inputRate) + outputTokens * outputRate);
        if (amount >= 10_000_000_000_000_000m)
            throw new ArgumentOutOfRangeException(nameof(inputTokens), "Cost exceeds ledger capacity.");
        return decimal.Round(amount, 12, MidpointRounding.AwayFromZero);
    }
}
