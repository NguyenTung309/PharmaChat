namespace PharmaChat.Agents.Core.Compliance;

public enum ComplianceStatus
{
    Allowed,
    Blocked,
    Escalated
}

public sealed record ComplianceResult(
    ComplianceStatus Status,
    string? RuleCode = null,
    string? ModifiedText = null,
    string? EscalateMessage = null);
