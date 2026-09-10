namespace PharmaChat.Domain.Common;

public interface ITenantOwned
{
    Guid TenantId { get; }
}
