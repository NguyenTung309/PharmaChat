using Grpc.Net.Client;
using System.Text.Json;
using PharmaChat.Infrastructure.Configuration;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Rag;
using AgentProto = PharmaChat.AgentService;

namespace PharmaChat.Api.Services;

public sealed class AgentGrpcClient : IChatAgent, IAgentProviderGateway, IDisposable
{
    private readonly Lazy<GrpcChannel> _channelLazy;
    private readonly Lazy<AgentProto.ChatAgent.ChatAgentClient> _clientLazy;
    private readonly string? _apiKey;
    private readonly ILogger<AgentGrpcClient> _logger;

    public AgentGrpcClient(IConfiguration config, ILogger<AgentGrpcClient> logger)
    {
        _logger = logger;
        var agentUrl = config["AgentService:Url"] ?? "http://localhost:5001";
        _apiKey = config["AgentService:ApiKey"];
        _channelLazy = new Lazy<GrpcChannel>(() => GrpcChannel.ForAddress(agentUrl));
        _clientLazy = new Lazy<AgentProto.ChatAgent.ChatAgentClient>(
            () => new AgentProto.ChatAgent.ChatAgentClient(_channelLazy.Value));
    }

    public async Task<ChatAgentReply> ReplyAsync(ChatAgentRequest request, CancellationToken ct = default)
    {
        var client = _clientLazy.Value;
        var grpcRequest = new AgentProto.ChatRequest
        {
            TenantId = request.TenantId.ToString(),
            UserText = request.UserText,
            KbModuleCode = request.KbModuleCode ?? "",
            MessageId = request.MessageId?.ToString() ?? "",
            JobId = request.JobId?.ToString() ?? "",
            AttemptNumber = request.AttemptNumber
        };

        if (request.ConversationId.HasValue)
            grpcRequest.ConversationId = request.ConversationId.Value.ToString();

        if (request.ContactId.HasValue)
            grpcRequest.ContactId = request.ContactId.Value.ToString();
        if (request.Cart is not null) grpcRequest.Cart = AgentProto.SalesProtoMapping.ToProto(request.Cart);

        if (!string.IsNullOrEmpty(request.SenderHandle))
            grpcRequest.SenderHandle = request.SenderHandle;

        if (!string.IsNullOrEmpty(request.SourcePlatform))
            grpcRequest.SourcePlatform = request.SourcePlatform;

        foreach (var turn in request.History)
            grpcRequest.History.Add(new AgentProto.ChatTurn { Role = turn.Role, Content = turn.Content });

        if (request.KbModuleCodes is { Count: > 0 })
            grpcRequest.KbModuleCodes.AddRange(request.KbModuleCodes);

        if (request.ContactFacts is { Count: > 0 })
            grpcRequest.ContactFacts.AddRange(request.ContactFacts);

        _logger.LogDebug("gRPC call to AgentService for tenant {TenantId}", request.TenantId);

        var headers = new Grpc.Core.Metadata();
        if (!string.IsNullOrEmpty(_apiKey))
            headers.Add("x-api-key", _apiKey);

        var grpcResponse = await client.ChatReplyAsync(grpcRequest, headers: headers, deadline: DateTime.UtcNow.AddSeconds(30), cancellationToken: ct);

        var citations = grpcResponse.Citations.Select(c =>
            new RagChunk(c.KbVersionId, c.ModuleCode, c.Snippet, c.Score,
                Guid.TryParse(c.TenantId,out var tenant) ? tenant : null,
                Guid.TryParse(c.GenerationId,out var generation) ? generation : null,
                c.HasChunkIndex ? c.ChunkIndex : null, string.IsNullOrEmpty(c.EvidenceRef) ? null : c.EvidenceRef)).ToList();

        return new ChatAgentReply(
            Text: grpcResponse.Text,
            Citations: citations,
            InputTokens: grpcResponse.InputTokens,
            OutputTokens: grpcResponse.OutputTokens,
            UsdCost: (decimal)grpcResponse.UsdCost,
            LatencyMs: grpcResponse.LatencyMs,
            Intent: grpcResponse.Intent,
            Blocked: grpcResponse.Blocked,
            BlockReason: grpcResponse.BlockReason,
            Escalate: grpcResponse.Escalate,
            SalesAction: AgentProto.SalesProtoMapping.FromProto(grpcResponse.SalesAction));
    }

    public async Task<AiRuntimeStatus?> GetRuntimeStatusAsync(CancellationToken ct = default)
    {
        try
        {
            var headers = new Grpc.Core.Metadata();
            if (!string.IsNullOrEmpty(_apiKey)) headers.Add("x-api-key", _apiKey);
            var response = await _clientLazy.Value.GetRuntimeStatusAsync(new AgentProto.RuntimeStatusRequest(),
                headers: headers, deadline: DateTime.UtcNow.AddSeconds(2), cancellationToken: ct);
            return JsonSerializer.Deserialize<AiRuntimeStatus>(response.StatusJson);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is Grpc.Core.RpcException or JsonException or ArgumentException)
        {
            _logger.LogWarning("Agent runtime metadata unavailable");
            return null;
        }
    }

    public async Task<ProviderTestResult> TestProviderAsync(Guid tenant,string target,string profile,CancellationToken ct=default)
    {
        var headers=new Grpc.Core.Metadata();
        if(!string.IsNullOrEmpty(_apiKey)) headers.Add("x-api-key",_apiKey);
        var response=await _clientLazy.Value.TestProviderAsync(new AgentProto.ProviderTestRequest {
            TenantId=tenant.ToString(),Target=target,ProfileId=profile },headers:headers,deadline:DateTime.UtcNow.AddSeconds(60),cancellationToken:ct);
        return JsonSerializer.Deserialize<ProviderTestResult>(response.ResultJson) ?? throw new InvalidOperationException("Invalid provider test response.");
    }

    public async IAsyncEnumerable<ChatAgentStreamChunk> StreamReplyAsync(ChatAgentRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var reply = await ReplyAsync(request, ct);
        yield return new ChatAgentStreamChunk(reply.Text, true, reply);
    }

    public void Dispose()
    {
        if (_channelLazy.IsValueCreated)
            _channelLazy.Value.Dispose();
    }
}
