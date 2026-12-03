using Grpc.Core;
using Grpc.Core.Interceptors;

namespace PharmaChat.AgentService;

/// <summary>
/// Validates that incoming gRPC calls carry a matching x-api-key header.
/// When the configured key is empty or missing, authentication is skipped
/// (dev/local mode).
/// </summary>
public sealed class ApiKeyInterceptor : Interceptor
{
    private readonly string _expectedKey;
    private readonly ILogger<ApiKeyInterceptor> _logger;

    public ApiKeyInterceptor(IConfiguration config, ILogger<ApiKeyInterceptor> logger)
    {
        _expectedKey = config["Agent:ApiKey"] ?? config["AgentService:ApiKey"] ?? string.Empty;
        _logger = logger;
    }

    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request, ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        if(context.Method.EndsWith("/TestProvider",StringComparison.Ordinal) && string.IsNullOrWhiteSpace(_expectedKey))
            throw new RpcException(new Status(StatusCode.Unauthenticated,"Internal provider tests require an API key."));
        if (!string.IsNullOrEmpty(_expectedKey))
        {
            var providedKey = context.RequestHeaders.GetValue("x-api-key");
            if (providedKey != _expectedKey)
            {
                _logger.LogWarning("Invalid or missing API key from {Peer}", context.Peer);
                throw new RpcException(new Status(StatusCode.Unauthenticated, "Invalid API key"));
            }
        }

        return await continuation(request, context);
    }
}
