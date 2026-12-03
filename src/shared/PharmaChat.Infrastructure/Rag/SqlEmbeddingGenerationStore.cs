using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace PharmaChat.Infrastructure.Rag;

public sealed record KbGenerationSource(Guid VersionId, Guid ModuleId, string ModuleCode, string ContentMd);
public sealed record GenerationSourceSnapshot(EmbeddingGenerationSnapshot? Active, IReadOnlyList<KbGenerationSource> Sources)
{
    public string SourceHash => EmbeddingIdentity.Hash(string.Join("\n", Sources.OrderBy(s => s.VersionId)
        .Select(s => $"{s.ModuleId:N}:{s.VersionId:N}:{s.ModuleCode}:{EmbeddingIdentity.Hash(s.ContentMd)}")));
}

/// <summary>Short serializable SQL snapshots; no provider calls while holding SQL locks.</summary>
public sealed partial class SqlEmbeddingGenerationStore(string connectionString) : IActiveKbVersionResolver
{
    public async Task<ActiveKbSnapshot> ResolveActiveSnapshotAsync(Guid tenantId,
        IReadOnlyCollection<string>? moduleCodes, CancellationToken ct = default)
    {
        await using var c = new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var tx = (SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var generation = await ReadActiveAsync(c, tx, tenantId, ct);
        await using var cmd = Command(c, tx, """
            SELECT v.id,m.code,em.content_hash,em.chunk_hashes,v.content_checksum,em.collection_name
            FROM kb_modules m JOIN kb_versions v ON v.id=m.active_version_id AND v.kb_module_id=m.id
            LEFT JOIN embedding_manifests em ON em.tenant_id=m.tenant_id AND em.generation_id=@generation AND em.kb_version_id=v.id
            WHERE m.tenant_id=@tenant AND m.deleted_at IS NULL AND m.status='active'
              AND v.deleted_at IS NULL AND v.status='deployed'
            """, ("@tenant", tenantId), ("@generation", generation?.GenerationId));
        var ids = new List<Guid>(); var versions = new Dictionary<Guid, ActiveKbVersion>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        while (await reader.ReadAsync(ct))
        {
            var module = reader.GetString(1);
            if (moduleCodes is { Count: > 0 } && !moduleCodes.Contains(module, StringComparer.Ordinal)) continue;
            var id = reader.GetGuid(0); ids.Add(id);
            // Missing or changed manifest makes the whole requested snapshot unavailable.
            if (reader.IsDBNull(2) || reader.GetString(2) != reader.GetString(4)) continue;
            versions[id] = new(id, module, reader.GetString(2), JsonSerializer.Deserialize<string[]>(reader.GetString(3))!,
                reader.IsDBNull(5)?generation?.Collection:reader.GetString(5));
        }
        await tx.CommitAsync(ct);
        return new(ids, generation) { Versions = versions };
    }

    public async Task<GenerationSourceSnapshot> CaptureAsync(Guid tenant, CancellationToken ct = default)
    {
        await using var c = new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var tx = (SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var result = await CaptureAsync(c, tx, tenant, ct); await tx.CommitAsync(ct); return result;
    }
    private static async Task<GenerationSourceSnapshot> CaptureAsync(SqlConnection c, SqlTransaction tx, Guid tenant, CancellationToken ct)
    {
        var active = await ReadActiveAsync(c, tx, tenant, ct);
        await using var cmd = Command(c, tx, """
            SELECT v.id,m.id,m.code,v.content_md FROM kb_modules m
            JOIN kb_versions v ON v.id=m.active_version_id AND v.kb_module_id=m.id
            WHERE m.tenant_id=@tenant AND m.deleted_at IS NULL AND m.status='active' AND v.deleted_at IS NULL AND v.status='deployed'
            ORDER BY v.id
            """, ("@tenant", tenant));
        var sources = new List<KbGenerationSource>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) sources.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3)));
        return new(active, sources);
    }

    private static async Task<EmbeddingGenerationSnapshot?> ReadActiveAsync(SqlConnection c, SqlTransaction tx, Guid tenant, CancellationToken ct)
    {
        await using var cmd = Command(c, tx, """
            SELECT g.generation_id,g.profile_id,g.collection_name,g.dimension,g.config_revision
            FROM embedding_active a JOIN embedding_generations g ON g.tenant_id=a.tenant_id AND g.generation_id=a.generation_id
            WHERE a.tenant_id=@tenant
            """, ("@tenant", tenant));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(r.GetGuid(0),r.GetString(1),r.GetString(2),r.GetInt32(3),r.GetString(4)) : null;
    }

    public async Task<bool> IsOperationAppliedAsync(Guid tenant, Guid operation, CancellationToken ct)
    {
        await using var c = new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var cmd = Command(c,null,"""
            SELECT COUNT(*) FROM embedding_generations WHERE tenant_id=@tenant AND operation_id=@operation
            """,("@tenant",tenant),("@operation",operation));
        return (int)(await cmd.ExecuteScalarAsync(ct))! == 1;
    }

    public async Task<bool> ActivateAsync(Guid tenant, Guid jobId, long fence, GenerationSourceSnapshot expected,
        EmbeddingGenerationSnapshot candidate, IReadOnlyDictionary<Guid, IReadOnlyList<string>> manifests, CancellationToken ct)
    {
        await using var c = new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var tx = (SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        // The worker fence is checked and locked in the same transaction as the active pointer.
        await using var lease = Command(c,tx,"""
            SELECT COUNT(*) FROM background_jobs WITH(UPDLOCK,HOLDLOCK) WHERE tenant_id=@tenant AND id=@job
            AND fence=@fence AND status='running' AND lease_until>SYSDATETIMEOFFSET()
            """,("@tenant",tenant),("@job",jobId),("@fence",fence));
        if ((int)(await lease.ExecuteScalarAsync(ct))! != 1) return false;
        var current = await CaptureAsync(c,tx,tenant,ct);
        if (current.Active?.GenerationId != expected.Active?.GenerationId || current.SourceHash != expected.SourceHash) return false;
        await using var insert = Command(c,tx,"""
            INSERT INTO embedding_generations(tenant_id,generation_id,profile_id,collection_name,dimension,config_revision,source_hash,operation_id)
            VALUES(@tenant,@generation,@profile,@collection,@dimension,@config,@source,@job)
            """,("@tenant",tenant),("@generation",candidate.GenerationId),("@profile",candidate.ProfileId),
            ("@collection",candidate.Collection),("@dimension",candidate.Dimension),("@config",candidate.ConfigRevision),("@source",expected.SourceHash),("@job",jobId));
        await insert.ExecuteNonQueryAsync(ct);
        foreach(var s in expected.Sources)
            await WriteManifestAsync(c,tx,tenant,candidate.GenerationId,s.VersionId,s.ModuleCode,s.ContentMd,manifests[s.VersionId],ct);
        await using var activate = Command(c,tx,"""
            UPDATE embedding_active SET generation_id=@generation WHERE tenant_id=@tenant;
            IF @@ROWCOUNT=0 INSERT INTO embedding_active(tenant_id,generation_id) VALUES(@tenant,@generation);
            """,("@tenant",tenant),("@generation",candidate.GenerationId));
        await activate.ExecuteNonQueryAsync(ct); await tx.CommitAsync(ct); return true;
    }

    private static async Task WriteManifestAsync(SqlConnection c, SqlTransaction tx, Guid tenant, Guid generation,
        Guid version, string module, string content, IReadOnlyList<string> hashes, CancellationToken ct, string? collection = null)
    {
        await using var cmd=Command(c,tx,"""
            DELETE FROM embedding_manifests WHERE tenant_id=@tenant AND generation_id=@generation AND kb_version_id=@version;
            INSERT INTO embedding_manifests(tenant_id,generation_id,kb_version_id,module_code,content_hash,chunk_hashes,collection_name)
            VALUES(@tenant,@generation,@version,@module,@hash,@chunks,@collection)
            """,("@tenant",tenant),("@generation",generation),("@version",version),("@module",module),
            ("@hash",EmbeddingIdentity.Hash(content)),("@chunks",JsonSerializer.Serialize(hashes)),("@collection",collection));
        await cmd.ExecuteNonQueryAsync(ct);
    }
    public static SqlCommand Command(SqlConnection c, SqlTransaction? tx, string sql, params (string Key,object? Value)[] values)
    {
        var cmd=new SqlCommand(sql,c,tx); foreach(var (key,value) in values) cmd.Parameters.AddWithValue(key,value??DBNull.Value); return cmd;
    }
}
