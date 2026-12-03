using System.Data;
using Microsoft.Data.SqlClient;
using PharmaChat.Domain.KnowledgeBase;

namespace PharmaChat.Infrastructure.Rag;

public sealed record RetiredKbArtifact(Guid TenantId, Guid OperationId, long Fence, string Collection);

public sealed partial class SqlEmbeddingGenerationStore
{
    public static string PublishArtifactCollection(Guid tenant, Guid operation, long fence) => $"kbp_{tenant:N}_{operation:N}_{fence}";

    public async Task<string?> RegisterPublishArtifactAsync(KbPublishOperation operation, long fence, CancellationToken ct)
    {
        var collection=PublishArtifactCollection(operation.TenantId,operation.Id,fence);
        await using var c=new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var cmd=Command(c,tx,"""
            IF EXISTS(SELECT 1 FROM background_jobs WITH(UPDLOCK,HOLDLOCK)
                WHERE id=@job AND tenant_id=@tenant AND kind='kb_publish' AND fence=@fence
                  AND status='running' AND lease_until>SYSDATETIMEOFFSET())
              AND EXISTS(SELECT 1 FROM kb_publish_operations WHERE tenant_id=@tenant AND id=@operation AND job_id=@job AND applied_at IS NULL)
            BEGIN
                IF NOT EXISTS(SELECT 1 FROM kb_publish_artifacts WHERE tenant_id=@tenant AND operation_id=@operation AND fence=@fence)
                    INSERT INTO kb_publish_artifacts(tenant_id,operation_id,fence,collection_name) VALUES(@tenant,@operation,@fence,@collection);
                SELECT collection_name FROM kb_publish_artifacts WHERE tenant_id=@tenant AND operation_id=@operation AND fence=@fence AND state='staged';
            END
            """,("@tenant",operation.TenantId),("@job",operation.JobId),("@operation",operation.Id),("@fence",fence),("@collection",collection));
        var result=await cmd.ExecuteScalarAsync(ct) as string; await tx.CommitAsync(ct); return result;
    }

    public async Task<RetiredKbArtifact?> ClaimArtifactCleanupAsync(CancellationToken ct = default)
    {
        await using var c=new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var cmd=Command(c,tx,"""
            UPDATE a SET state='retired'
            FROM kb_publish_artifacts a JOIN kb_publish_operations o ON o.id=a.operation_id AND o.tenant_id=a.tenant_id
              JOIN background_jobs j WITH(UPDLOCK,HOLDLOCK) ON j.id=o.job_id AND j.tenant_id=o.tenant_id
            WHERE a.state='staged' AND (j.fence<>a.fence OR j.status IN ('succeeded','failed')
                OR (j.status='running' AND j.lease_until<=SYSDATETIMEOFFSET()));
            ;WITH due AS (
                SELECT TOP(1) * FROM kb_publish_artifacts WITH(UPDLOCK,ROWLOCK)
                WHERE state='retired' AND next_cleanup_at<=SYSDATETIMEOFFSET()
                ORDER BY next_cleanup_at,operation_id,fence
            )
            UPDATE due SET next_cleanup_at=DATEADD(second,60,SYSDATETIMEOFFSET())
                OUTPUT inserted.tenant_id,inserted.operation_id,inserted.fence,inserted.collection_name;
            """);
        RetiredKbArtifact? result=null;
        await using(var r=await cmd.ExecuteReaderAsync(ct))
            if(await r.ReadAsync(ct)) result=new(r.GetGuid(0),r.GetGuid(1),r.GetInt64(2),r.GetString(3));
        await tx.CommitAsync(ct); return result;
    }

    public async Task FinishArtifactCleanupAsync(RetiredKbArtifact artifact, bool success, CancellationToken ct = default)
    {
        await using var c=new SqlConnection(connectionString); await c.OpenAsync(ct);
        // Keep retirement tombstones: a delayed create request may arrive after a successful drop.
        await using var cmd=Command(c,null,"""
            UPDATE kb_publish_artifacts SET cleanup_error=CASE WHEN @success=1 THEN NULL ELSE 'vector_cleanup_unavailable' END,
                cleaned_at=CASE WHEN @success=1 THEN SYSDATETIMEOFFSET() ELSE cleaned_at END,
                next_cleanup_at=DATEADD(second,CASE WHEN @success=1 THEN 43200 ELSE 30 END,SYSDATETIMEOFFSET())
            WHERE tenant_id=@tenant AND operation_id=@operation AND fence=@fence AND state='retired' AND collection_name=@collection
            """,("@tenant",artifact.TenantId),("@operation",artifact.OperationId),("@fence",artifact.Fence),("@collection",artifact.Collection),("@success",success));
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
