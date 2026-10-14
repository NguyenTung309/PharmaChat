namespace PharmaChat.Agents.Core.Chat;

public sealed record ChatAgentRequest(
    Guid TenantId,
    Guid? ConversationId,
    string? KbModuleCode,
    string UserText,
    IReadOnlyList<ChatTurn> History,
    string? SenderHandle = null,
    string? SourcePlatform = null,
    string? CustomSystemPrompt = null,
    IReadOnlyList<string>? ContactFacts = null,
    IReadOnlyList<string>? KbModuleCodes = null,
    Guid? ContactId = null
);

public sealed record ChatTurn(string Role, string Content);
