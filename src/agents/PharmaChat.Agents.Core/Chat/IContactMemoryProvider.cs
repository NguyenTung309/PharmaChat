namespace PharmaChat.Agents.Core.Chat;

/// <summary>
/// Loads contact memory facts for a given contact.
/// Implementations query Qdrant (with relevance against <paramref name="query"/>)
/// or fall back to SQL.
/// </summary>
public interface IContactMemoryProvider
{
    Task<IReadOnlyList<string>> LoadFactsAsync(Guid tenantId, Guid contactId, string query, CancellationToken ct = default);
}

/// <summary>
/// No-op implementation when contactId is null (anonymous user).
/// </summary>
public sealed class NullContactMemoryProvider : IContactMemoryProvider
{
    public Task<IReadOnlyList<string>> LoadFactsAsync(Guid tenantId, Guid contactId, string query, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
}
