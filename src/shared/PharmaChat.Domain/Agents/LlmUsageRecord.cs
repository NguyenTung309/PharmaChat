namespace PharmaChat.Domain.Agents;

public sealed record LlmUsageRecord(decimal ReportedUsd, decimal ChargedUsd, bool IsEstimated);
