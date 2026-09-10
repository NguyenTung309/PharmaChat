namespace PharmaChat.Agents.Core.Chat;

public interface IChatAgent
{
    Task<ChatAgentReply> ReplyAsync(ChatAgentRequest request, CancellationToken ct = default);
    IAsyncEnumerable<ChatAgentStreamChunk> StreamReplyAsync(ChatAgentRequest request, CancellationToken ct = default);
}
