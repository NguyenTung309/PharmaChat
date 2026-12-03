using PharmaChat.Infrastructure.Configuration;
namespace PharmaChat.Api.Services;
public interface IAgentProviderGateway
{
    Task<AiRuntimeStatus?> GetRuntimeStatusAsync(CancellationToken ct=default);
    Task<ProviderTestResult> TestProviderAsync(Guid tenant,string target,string profile,CancellationToken ct=default);
}
