namespace PharmaChat.Domain.Auth;

using PharmaChat.Domain.Common;

public sealed class Permission : BaseEntity
{
    public string Code { get; private set; } = string.Empty;
    public string? Description { get; private set; }

    private Permission() { }

    public static Permission Create(string code, string? description = null)
    {
        return new Permission
        {
            Id = Guid.NewGuid(),
            Code = code,
            Description = description,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }
}
