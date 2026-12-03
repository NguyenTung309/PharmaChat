namespace PharmaChat.Domain.Agents;

public sealed record LlmBudgetReservation(DateOnly MonthUtc, decimal MaximumUsd, string Status);
