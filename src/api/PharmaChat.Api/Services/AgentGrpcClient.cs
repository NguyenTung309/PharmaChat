using Grpc.Net.Client;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Rag;
using AgentProto = PharmaChat.AgentService;

namespace PharmaChat.Api.Services;

public sealed class AgentGrpcClient : IChatAgent, IDisposable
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
            KbModuleCode = request.KbModuleCode ?? ""
        };

        if (request.ConversationId.HasValue)
            grpcRequest.ConversationId = request.ConversationId.Value.ToString();

        if (request.ContactId.HasValue)
            grpcRequest.ContactId = request.ContactId.Value.ToString();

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
            new RagChunk(c.KbVersionId, c.ModuleCode, c.Snippet, c.Score)).ToList();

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
            Escalate: grpcResponse.Escalate);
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