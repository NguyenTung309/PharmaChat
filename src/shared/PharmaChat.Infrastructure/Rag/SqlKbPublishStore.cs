using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using PharmaChat.Domain.KnowledgeBase;
namespace PharmaChat.Infrastructure.Rag;

public sealed partial class SqlEmbeddingGenerationStore
{
    public async Task<KbPublishOperation?> ReadPublishAsync(Guid tenant, Guid operation, CancellationToken ct = default)
    {
        await using var c=new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var cmd=Command(c,null,"SELECT id,tenant_id,request_id,job_id,version_id,module_id,expected_active_version_id,content_md,content_checksum,module_code,generation_json,actor_id,created_at,applied_at,action FROM kb_publish_operations WHERE tenant_id=@tenant AND id=@operation",("@tenant",tenant),("@operation",operation));
        await using var r=await cmd.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct)) return null;
        return new() { Id=r.GetGuid(0),TenantId=r.GetGuid(1),RequestId=r.GetGuid(2),JobId=r.GetGuid(3),VersionId=r.GetGuid(4),ModuleId=r.GetGuid(5),
            ExpectedActiveVersionId=r.IsDBNull(6)?null:r.GetGuid(6),ContentMd=r.GetString(7),ContentChecksum=r.GetString(8),ModuleCode=r.GetString(9),GenerationJson=r.GetString(10),
            ActorId=r.IsDBNull(11)?null:r.GetGuid(11),CreatedAt=r.GetFieldValue<DateTimeOffset>(12),AppliedAt=r.IsDBNull(13)?null:r.GetFieldValue<DateTimeOffset>(13),Action=r.GetString(14) };
    }

    public async Task<bool> CanStagePublishAsync(KbPublishOperation operation,long fence,CancellationToken ct)
    {
        await using var c=new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var cmd=Command(c,null,"""
            SELECT COUNT(*) FROM kb_publish_operations o
            JOIN background_jobs j ON j.id=o.job_id AND j.tenant_id=o.tenant_id
            JOIN kb_versions v ON v.id=o.version_id AND v.kb_module_id=o.module_id
            JOIN kb_modules m ON m.id=o.module_id AND m.tenant_id=o.tenant_id
            WHERE o.id=@operation AND o.tenant_id=@tenant AND o.job_id=@job AND o.applied_at IS NULL
              AND j.kind='kb_publish' AND j.status='running' AND j.fence=@fence AND j.lease_until>SYSDATETIMEOFFSET()
              AND ((o.action='deploy' AND v.status='draft' AND v.deployed_at IS NULL)
                OR (o.action='restore' AND v.status='archived' AND v.deployed_at IS NOT NULL))
              AND v.publish_job_id=j.id AND v.deleted_at IS NULL
              AND v.content_checksum=o.content_checksum AND m.status='active' AND m.deleted_at IS NULL
              AND (m.active_version_id=o.expected_active_version_id OR (m.active_version_id IS NULL AND o.expected_active_version_id IS NULL))
            """,("@tenant",operation.TenantId),("@operation",operation.Id),("@job",operation.JobId),("@fence",fence));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct))==1;
    }

    public async Task<bool> ActivatePublishAsync(KbPublishOperation operation,long fence,IReadOnlyList<string> hashes,CancellationToken ct)
    {
        var generation=JsonSerializer.Deserialize<EmbeddingGenerationSnapshot>(operation.GenerationJson)!;
        await using var c=new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var lease=Command(c,tx,"""
            SELECT COUNT(*) FROM background_jobs WITH(UPDLOCK,HOLDLOCK)
            WHERE tenant_id=@tenant AND id=@job AND kind='kb_publish' AND fence=@fence
              AND status='running' AND lease_until>SYSDATETIMEOFFSET()
            """,("@tenant",operation.TenantId),("@job",operation.JobId),("@fence",fence));
        if((int)(await lease.ExecuteScalarAsync(ct))! != 1) return false;
        await using var applied=Command(c,tx,"SELECT applied_at FROM kb_publish_operations WITH(UPDLOCK,HOLDLOCK) WHERE tenant_id=@tenant AND id=@operation AND job_id=@job",
            ("@tenant",operation.TenantId),("@operation",operation.Id),("@job",operation.JobId));
        var marker=await applied.ExecuteScalarAsync(ct);
        if(marker is null) return false;
        if(marker is not DBNull) { await tx.CommitAsync(ct); return true; }
        var active=await ReadActiveAsync(c,tx,operation.TenantId,ct);
        if(active!=generation) return false;
        var collection=PublishArtifactCollection(operation.TenantId,operation.Id,fence);
        await using var artifact=Command(c,tx,"SELECT COUNT(*) FROM kb_publish_artifacts WITH(UPDLOCK,HOLDLOCK) WHERE tenant_id=@tenant AND operation_id=@operation AND fence=@fence AND collection_name=@collection AND state='staged'",
            ("@tenant",operation.TenantId),("@operation",operation.Id),("@fence",fence),("@collection",collection));
        if((int)(await artifact.ExecuteScalarAsync(ct))! != 1) return false;
        await using var current=Command(c,tx,"""
            SELECT COUNT(*) FROM kb_versions v WITH(UPDLOCK,HOLDLOCK) JOIN kb_modules m WITH(UPDLOCK,HOLDLOCK) ON m.id=v.kb_module_id
            WHERE v.id=@version AND m.id=@module AND m.tenant_id=@tenant AND m.code=@code
              AND m.status='active' AND m.deleted_at IS NULL AND v.deleted_at IS NULL
              AND ((@action='deploy' AND v.status='draft' AND v.deployed_at IS NULL)
                OR (@action='restore' AND v.status='archived' AND v.deployed_at IS NOT NULL))
              AND v.publish_job_id=@job
              AND (v.ingestion_status IS NULL OR v.ingestion_status='ready')
              AND v.content_checksum=@checksum AND CONVERT(VARBINARY(MAX),v.content_md)=CONVERT(VARBINARY(MAX),@content)
              AND (m.active_version_id=@expected OR (m.active_version_id IS NULL AND @expected IS NULL))
            """,("@tenant",operation.TenantId),("@version",operation.VersionId),("@module",operation.ModuleId),("@code",operation.ModuleCode),
            ("@job",operation.JobId),("@checksum",operation.ContentChecksum),("@content",operation.ContentMd),("@expected",operation.ExpectedActiveVersionId),("@action",operation.Action));
        if((int)(await current.ExecuteScalarAsync(ct))! != 1) return false;
        await WriteManifestAsync(c,tx,operation.TenantId,generation.GenerationId,operation.VersionId,operation.ModuleCode,operation.ContentMd,hashes,ct,collection);
        await using var update=Command(c,tx,"""
            UPDATE kb_versions SET status='archived',updated_at=SYSDATETIMEOFFSET() WHERE kb_module_id=@module AND status='deployed' AND id<>@version;
            UPDATE kb_versions SET status='deployed',deployed_at=COALESCE(deployed_at,SYSDATETIMEOFFSET()),publish_job_id=NULL,updated_at=SYSDATETIMEOFFSET() WHERE id=@version;
            UPDATE kb_modules SET active_version_id=@version,updated_at=SYSDATETIMEOFFSET() WHERE id=@module AND tenant_id=@tenant;
            INSERT INTO audit_logs(id,tenant_id,actor_id,actor_type,action,target_id,correlation_id,created_at)
            VALUES(NEWID(),@tenant,@actor,CASE WHEN @actor IS NULL THEN 'system' ELSE 'staff' END,CASE @action WHEN 'restore' THEN 'kb.restored' ELSE 'kb.published' END,@version,@operation,SYSDATETIMEOFFSET());
            UPDATE kb_publish_artifacts SET state='published' WHERE tenant_id=@tenant AND operation_id=@operation AND fence=@fence AND state='staged';
            UPDATE kb_publish_operations SET applied_at=SYSDATETIMEOFFSET() WHERE id=@operation AND tenant_id=@tenant AND applied_at IS NULL;
            """,("@tenant",operation.TenantId),("@module",operation.ModuleId),("@version",operation.VersionId),("@operation",operation.Id),("@actor",operation.ActorId),("@action",operation.Action),("@fence",fence));
        await update.ExecuteNonQueryAsync(ct); await tx.CommitAsync(ct); return true;
    }
}
