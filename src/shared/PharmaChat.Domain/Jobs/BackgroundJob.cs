using System.Text.Json;
using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.Jobs;

public sealed class BackgroundJob : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? ConversationId { get; set; }
    public Guid? MessageId { get; set; }
    public Guid? DependsOnJobId { get; set; }
    public long Sequence { get; set; }
    public string Kind { get; set; } = "";
    public string DedupeKey { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public string Status { get; set; } = "pending";
    public int Attempts { get; set; }
    public int MaxAttempts { get; set; } = 3;
    public DateTimeOffset NextRunAt { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public string? LeaseOwner { get; set; }
    public long Fence { get; set; }
    public bool DispatchStarted { get; set; }
    public string? ProgressPhase { get; set; }
    public int CompletedCount { get; set; }
    public int? TotalCount { get; set; }
    public string? ErrorCode { get; set; }
    public Guid CorrelationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static BackgroundJob Create(Guid tenant, string kind, string key, string payload, DateTimeOffset now)
    {
        if (tenant == Guid.Empty || string.IsNullOrWhiteSpace(kind) || kind.Length > 64 ||
            string.IsNullOrWhiteSpace(key) || key.Length > 128 || payload.Length > 262144)
            throw new ArgumentException("Invalid job input.");
        using var json = JsonDocument.Parse(payload);
        if (json.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Job payload must be an object.");
        return new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenant,
            Kind = kind,
            DedupeKey = key,
            PayloadJson = payload,
            CreatedAt = now,
            UpdatedAt = now,
            NextRunAt = now,
            CorrelationId = Guid.NewGuid()
        };
    }
}
