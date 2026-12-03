using Grpc.Core;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Infrastructure.Configuration;
using System.Text.Json;

namespace PharmaChat.AgentService.Services;

public sealed class ChatAgentGrpcService : ChatAgent.ChatAgentBase
{
    private readonly IChatAgent _agent;
    private readonly ILogger<ChatAgentGrpcService> _logger;
    private readonly AiRuntimeConfiguration _runtime;
    private readonly AiProviderTester _tester;

    public ChatAgentGrpcService(IChatAgent agent, ILogger<ChatAgentGrpcService> logger, AiRuntimeConfiguration runtime, AiProviderTester tester)
    {
        _agent = agent;
        _logger = logger;
        _runtime = runtime;
        _tester = tester;
    }

    public override async Task<ProviderTestResponse> TestProvider(ProviderTestRequest request, ServerCallContext context)
    {
        if(!Guid.TryParse(request.TenantId,out var tenant) || tenant==Guid.Empty || request.Target is not ("llm" or "embedding")
            || request.ProfileId.Length>64) throw new RpcException(new Status(StatusCode.InvalidArgument,"Invalid provider test."));
        try { return new() { ResultJson=JsonSerializer.Serialize(await _tester.TestAsync(tenant,request.Target,request.ProfileId,context.CancellationToken)) }; }
        catch(OperationCanceledException) when(context.CancellationToken.IsCancellationRequested) { throw; }
        catch(Exception) { throw new RpcException(new Status(StatusCode.Unavailable,"Provider test unavailable.")); }
    }

    public override Task<RuntimeStatusResponse> GetRuntimeStatus(RuntimeStatusRequest request, ServerCallContext context)
        => Task.FromResult(new RuntimeStatusResponse { StatusJson = JsonSerializer.Serialize(AiRuntimeStatus.From(_runtime)) });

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
            ContactId: string.IsNullOrEmpty(request.ContactId) ? null : Guid.Parse(request.ContactId),
            MessageId: string.IsNullOrEmpty(request.MessageId) ? null : Guid.Parse(request.MessageId),
            JobId: string.IsNullOrEmpty(request.JobId) ? null : Guid.Parse(request.JobId),
            AttemptNumber: request.AttemptNumber > 0 ? request.AttemptNumber : 1,
            Cart: SalesProtoMapping.FromProto(request.Cart));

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

        if (reply.SalesAction is not null) response.SalesAction = SalesProtoMapping.ToProto(reply.SalesAction);

        foreach (var c in reply.Citations)
        {
            var citation = new AgentService.RagCitation
            {
                KbVersionId = c.KbVersionId,
                ModuleCode = c.ModuleCode,
                Snippet = c.Snippet,
                Score = c.Score,
                TenantId=c.TenantId?.ToString() ?? "", GenerationId=c.GenerationId?.ToString() ?? "", EvidenceRef=c.EvidenceRef ?? ""
            };
            if (c.ChunkIndex.HasValue) citation.ChunkIndex = c.ChunkIndex.Value;
            response.Citations.Add(citation);
        }

        return response;
    }
}
