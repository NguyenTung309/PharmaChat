using Grpc.Core;
using PharmaChat.Agents.Core.Chat;

namespace PharmaChat.AgentService.Services;

public sealed class ChatAgentGrpcService : ChatAgent.ChatAgentBase
{
    private readonly IChatAgent _agent;
    private readonly ILogger<ChatAgentGrpcService> _logger;

    public ChatAgentGrpcService(IChatAgent agent, ILogger<ChatAgentGrpcService> logger)
    {
        _agent = agent;
        _logger = logger;
    }

    public override async Task<AgentService.ChatResponse> ChatReply(AgentService.ChatRequest request, ServerCallContext context)
    {
        var tenantId = Guid.Parse(request.TenantId);

        var agentRequest = new ChatAgentRequest(
            TenantId: tenantId,
            ConversationId: string.IsNullOrEmpty(request.ConversationId) ? null : Guid.Parse(request.ConversationId),
            KbModuleCode: string.IsNullOrEmpty(request.KbModuleCode) ? null : request.KbModuleCode,
            UserText: request.UserText,
            History: request.History.Select(h => new PharmaChat.Agents.Core.Chat.ChatTurn(h.Role, h.Content)).ToList(),
            SenderHandle: string.IsNullOrEmpty(request.SenderHandle) ? null : request.SenderHandle,
            SourcePlatform: string.IsNullOrEmpty(request.SourcePlatform) ? null : request.SourcePlatform,
            ContactFacts: request.ContactFacts.Count > 0 ? request.ContactFacts.ToList() : null,
            KbModuleCodes: request.KbModuleCodes.Count > 0 ? request.KbModuleCodes.ToList() : null,
            ContactId: string.IsNullOrEmpty(request.ContactId) ? null : Guid.Parse(request.ContactId));

        _logger.LogInformation("gRPC ChatReply for tenant {TenantId}, text length {Len}",
            tenantId, request.UserText.Length);

        var reply = await _agent.ReplyAsync(agentRequest, context.CancellationToken);

        var response = new AgentService.ChatResponse
        {
            Text = reply.Text,
            InputTokens = reply.InputTokens,
            OutputTokens = reply.OutputTokens,
            UsdCost = (double)reply.UsdCost,
            LatencyMs = reply.LatencyMs,
            Intent = reply.Intent ?? "",
            Blocked = reply.Blocked,
            BlockReason = reply.BlockReason ?? "",
            Escalate = reply.Escalate
        };

        foreach (var c in reply.Citations)
        {
            response.Citations.Add(new AgentService.RagCitation
            {
                KbVersionId = c.KbVersionId,
                ModuleCode = c.ModuleCode,
                Snippet = c.Snippet,
                Score = c.Score
            });
        }

        return response;
    }
}
