using System.Text.Json;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Jobs;

namespace PharmaChat.Api.Services;

public sealed class OutboundPublisher(SqlJobStore jobs)
{
    // Save the message first for its SQL sequence; commit the job in the same transaction.
    public BackgroundJob Enqueue(Conversation conversation, Message message, BackgroundJob? dependsOn = null)
    {
        if (message.ConversationId != conversation.Id || message.TenantId != conversation.TenantId || message.Sequence <= 0 ||
            message.ContentType is not ("text" or "image") || (message.ContentType == "image") != (dependsOn is not null) ||
            (dependsOn is not null && (dependsOn.Kind != "meta_send" || dependsOn.TenantId != conversation.TenantId ||
                dependsOn.ConversationId != conversation.Id || dependsOn.Sequence >= message.Sequence || dependsOn.DependsOnJobId is not null)))
            throw new ArgumentException("Invalid outbound dependency.");
        var job = jobs.Enqueue(conversation.TenantId, "meta_send", message.Id.ToString(),
            JsonSerializer.Serialize(new OutboundMessage(message.Id, conversation.ModeRevision)));
        if (job.MessageId.HasValue && (job.MessageId != message.Id || job.ConversationId != conversation.Id ||
            job.Sequence != message.Sequence || job.DependsOnJobId != dependsOn?.Id)) throw new ArgumentException("Outbound identity already assigned.");
        if (job.MessageId.HasValue) return job;
        message.SetDelivery("queued");
        job.ConversationId = conversation.Id; job.MessageId = message.Id; job.Sequence = message.Sequence; job.DependsOnJobId = dependsOn?.Id;
        job.MaxAttempts = 6;
        return job;
    }
}
