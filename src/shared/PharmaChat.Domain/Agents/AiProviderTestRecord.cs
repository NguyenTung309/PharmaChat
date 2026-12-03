using PharmaChat.Domain.Common;
namespace PharmaChat.Domain.Agents;
public sealed class AiProviderTestRecord : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid AttemptId { get; set; }
    public string RuntimeHost { get; set; } = "";
    public string Target { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public string ConfigRevision { get; set; } = "";
    public DateTimeOffset TestedAt { get; set; }
}
