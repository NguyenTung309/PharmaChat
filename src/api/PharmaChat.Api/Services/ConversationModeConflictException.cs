namespace PharmaChat.Api.Services;

public sealed class ConversationModeConflictException(string code) : Exception(code);
