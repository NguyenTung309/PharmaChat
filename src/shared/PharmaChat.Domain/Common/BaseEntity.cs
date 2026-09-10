namespace PharmaChat.Domain.Common;

public abstract class BaseEntity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAt { get; protected set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; protected set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; protected set; }
    
    public bool IsDeleted => DeletedAt.HasValue;
    
    protected void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
    protected void SoftDelete() => DeletedAt = DateTimeOffset.UtcNow;
}
