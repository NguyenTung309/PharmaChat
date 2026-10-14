namespace PharmaChat.Api.Persistence;

public interface ITenantAccessor
{
    Guid TenantId { get; }
}

public sealed class TenantAccessor : ITenantAccessor
{
    private Guid _tenantId;
    private bool _isSet;

    public Guid TenantId => _tenantId;

    public bool IsSet => _isSet;

    // Scopes without a JWT (webhook handler, background workers, SignalR hub
    // invocations) get Guid.Empty; EF query filters then fail closed instead of throwing.
    public void Set(Guid tenantId)
    {
        _tenantId = tenantId;
        _isSet = true;
    }

    public void Clear()
    {
        _tenantId = Guid.Empty;
        _isSet = false;
    }
}
