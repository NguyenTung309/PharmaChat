namespace PharmaChat.Api.Persistence;

public interface ITenantAccessor
{
    Guid TenantId { get; }
}

public sealed class TenantAccessor : ITenantAccessor
{
    private Guid _tenantId;
    private bool _isSet;

    public Guid TenantId
    {
        get
        {
            if (!_isSet)
                throw new InvalidOperationException("TenantId has not been set. Ensure middleware runs before service resolution.");
            return _tenantId;
        }
    }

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
