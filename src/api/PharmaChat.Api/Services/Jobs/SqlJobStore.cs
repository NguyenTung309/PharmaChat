using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;

namespace PharmaChat.Api.Services.Jobs;

public sealed class SqlJobStore(AppDbContext db, TimeProvider clock, NotificationService? notifications = null)
{
    private static readonly HashSet<string> ErrorCodes = ["invalid_payment_dependency", "payment_image_unavailable", "image_transport_unavailable", "unsupported_message_type", "job_processing_failed", "provider_unavailable", "handler_not_registered", "attempts_exhausted", "delivery_unknown", "generation_profile_unavailable", "generation_source_changed", "generation_verification_failed", "generation_activation_conflict", "usage_persistence_failed", "publish_conflict", "publish_profile_unavailable", "publish_verification_failed", "publish_invalid_request", .. KbIngestionJobHandler.ErrorCodes];

    public Task<bool> FailAsync(Guid id, long fence, string errorCode, bool retryable, bool outcomeKnown = false, CancellationToken ct = default, TimeSpan? retryAfter = null)
    {
        // Persist stable codes only; provider error bodies may contain credentials or customer text.
        if (!ErrorCodes.Contains(errorCode)) errorCode = "job_processing_failed";
        return MutateAsync("""
            DECLARE @applied BIT=0;
            SELECT @applied=1 FROM background_jobs j WITH(UPDLOCK,HOLDLOCK)
            WHERE j.id=@id AND j.fence=@fence AND j.kind='kb_publish'
              AND EXISTS(SELECT 1 FROM kb_publish_operations o WHERE o.job_id=j.id AND o.tenant_id=j.tenant_id AND o.applied_at IS NOT NULL);
            UPDATE background_jobs SET
                status=CASE WHEN @applied=1 THEN 'succeeded' WHEN kind='meta_send' AND dispatch_started=1 AND @known=0 THEN 'delivery_unknown'
                    WHEN @retry=1 AND attempts<max_attempts THEN 'retry_wait' ELSE 'failed' END,
                error_code=CASE WHEN @applied=1 THEN NULL WHEN kind='meta_send' AND dispatch_started=1 AND @known=0 THEN 'delivery_unknown' ELSE @error END,
                next_run_at=DATEADD(second,CASE WHEN kind='meta_send' THEN
                    CASE WHEN @retryAfter>CASE attempts WHEN 1 THEN 5 WHEN 2 THEN 30 WHEN 3 THEN 120 WHEN 4 THEN 600 ELSE 1800 END
                    THEN @retryAfter ELSE CASE attempts WHEN 1 THEN 5 WHEN 2 THEN 30 WHEN 3 THEN 120 WHEN 4 THEN 600 ELSE 1800 END END
                    ELSE 30*attempts END,@now),lease_until=NULL,lease_owner=NULL,updated_at=@now,
                dispatch_started=CASE WHEN @known=1 THEN 0 ELSE dispatch_started END,
                progress_phase=CASE WHEN @applied=1 THEN 'completed' ELSE progress_phase END,
                completed_count=CASE WHEN @applied=1 THEN COALESCE(total_count,completed_count) ELSE completed_count END
            OUTPUT inserted.id,inserted.tenant_id,inserted.status,inserted.correlation_id INTO @changed
            WHERE id=@id AND fence=@fence AND status='running' AND lease_until>@now;
            """, id, fence, [new("@error", errorCode), new("@retry", retryable), new("@known", outcomeKnown),
                new("@retryAfter", (int)Math.Clamp(retryAfter?.TotalSeconds ?? 0, 0, int.MaxValue))], ct);
    }

    public Task<bool> MarkDispatchStartedAsync(Guid id, long fence, CancellationToken ct = default) =>
        UpdateRunningAsync(id, fence, "dispatch_started=1", [], ct);

    public Task<bool> HeartbeatAsync(Guid id, long fence, CancellationToken ct = default) =>
        UpdateRunningAsync(id, fence, "lease_until=@lease", [new("@lease", clock.GetUtcNow().AddSeconds(60))], ct);

    public Task<bool> ReportProgressAsync(Guid id, long fence, string phase, int completed, int? total, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(phase) || phase.Length > 64 || !phase.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ||
            completed < 0 || total < completed) throw new ArgumentException("Invalid progress.");
        return UpdateRunningAsync(id, fence, "progress_phase=@phase,completed_count=@completed,total_count=@total",
            [new("@phase", phase), new("@completed", completed), new("@total", (object?)total ?? DBNull.Value)], ct, broadcast: true);
    }
    public Task<bool> CompleteAsync(Guid id, long fence, CancellationToken ct = default) =>
        MutateAsync("""
            UPDATE background_jobs SET status='succeeded',lease_until=NULL,lease_owner=NULL,error_code=NULL,updated_at=@now
            OUTPUT inserted.id,inserted.tenant_id,inserted.status,inserted.correlation_id INTO @changed
            WHERE id=@id AND fence=@fence AND status='running' AND lease_until>@now;
            """, id, fence, [], ct);
    public BackgroundJob Enqueue(Guid tenant, string kind, string key, string payload)
    {
        var job = BackgroundJob.Create(tenant, kind, key, payload, clock.GetUtcNow());
        var existing = db.BackgroundJobs.Local.FirstOrDefault(j => j.TenantId == tenant && j.Kind == kind && j.DedupeKey == key)
            ?? db.BackgroundJobs.IgnoreQueryFilters().SingleOrDefault(j => j.TenantId == tenant && j.Kind == kind && j.DedupeKey == key);
        if (existing is not null)
        {
            if (existing.PayloadJson != payload) throw new InvalidOperationException("Job key already has another payload.");
            return existing;
        }
        db.BackgroundJobs.Add(job);
        return job;
    }

    public async Task<BackgroundJob?> ClaimAsync(string worker, CancellationToken ct = default, string? lane = null)
    {
        if (string.IsNullOrWhiteSpace(worker) || worker.Length > 128) throw new ArgumentException("Invalid worker.");
        // A committed activation is durable evidence of completion, including a crash on the last attempt.
        if(lane is null or "other") await MutateAsync("""
            UPDATE j SET status='succeeded',lease_until=NULL,lease_owner=NULL,error_code=NULL,progress_phase='completed',updated_at=@now
            OUTPUT inserted.id,inserted.tenant_id,inserted.status,inserted.correlation_id INTO @changed
            FROM background_jobs j WHERE j.kind='kb_publish'
              AND (j.status IN ('pending','retry_wait') OR (j.status='running' AND j.lease_until<=@now))
              AND EXISTS(SELECT 1 FROM kb_publish_operations o WHERE o.tenant_id=j.tenant_id AND o.job_id=j.id AND o.applied_at IS NOT NULL);
            """,Guid.Empty,0,[],ct);
        if(lane is null or "other") await MutateAsync("""
            UPDATE j SET status='succeeded',lease_until=NULL,lease_owner=NULL,error_code=NULL,updated_at=@now
            OUTPUT inserted.id,inserted.tenant_id,inserted.status,inserted.correlation_id INTO @changed
            FROM background_jobs j WHERE j.kind='embedding_reindex'
              AND (j.status IN ('pending','retry_wait') OR (j.status='running' AND j.lease_until<=@now))
              AND EXISTS(SELECT 1 FROM embedding_generations g WHERE g.tenant_id=j.tenant_id AND g.operation_id=j.id);
            """,Guid.Empty,0,[],ct);
        if(lane is null or "other") await MutateAsync("""
            UPDATE j SET status='succeeded',lease_until=NULL,lease_owner=NULL,error_code=NULL,
                completed_count=1,total_count=1,progress_phase='completed',updated_at=@now
            OUTPUT inserted.id,inserted.tenant_id,inserted.status,inserted.correlation_id INTO @changed
            FROM background_jobs j WHERE j.kind='kb_ingestion'
              AND (j.status IN ('pending','retry_wait') OR (j.status='running' AND j.lease_until<=@now))
              AND EXISTS(SELECT 1 FROM kb_documents d JOIN kb_versions v ON v.id=d.version_id
                  JOIN kb_modules m ON m.id=v.kb_module_id AND m.id=d.module_id
                  WHERE d.job_id=j.id AND d.tenant_id=j.tenant_id AND m.tenant_id=j.tenant_id
                    AND v.ingestion_job_id=j.id AND v.ingestion_status='ready');
            """,Guid.Empty,0,[],ct);
        await MutateAsync("""
            UPDATE background_jobs SET
                status=CASE WHEN kind='meta_send' AND dispatch_started=1 THEN 'delivery_unknown' ELSE 'failed' END,
                error_code=CASE WHEN kind='meta_send' AND dispatch_started=1 THEN 'delivery_unknown' ELSE 'attempts_exhausted' END,
                lease_until=NULL,lease_owner=NULL,updated_at=@now
            OUTPUT inserted.id,inserted.tenant_id,inserted.status,inserted.correlation_id INTO @changed
            WHERE status='running' AND lease_until<=@now
                AND ((kind='meta_send' AND dispatch_started=1) OR attempts>=max_attempts)
                AND NOT(kind='kb_publish' AND EXISTS(SELECT 1 FROM kb_publish_operations o WHERE o.tenant_id=background_jobs.tenant_id AND o.job_id=background_jobs.id AND o.applied_at IS NOT NULL))
                AND NOT(kind='embedding_reindex' AND EXISTS(SELECT 1 FROM embedding_generations g WHERE g.tenant_id=background_jobs.tenant_id AND g.operation_id=background_jobs.id))
                AND NOT(kind='kb_ingestion' AND EXISTS(SELECT 1 FROM kb_documents d JOIN kb_versions v ON v.id=d.version_id
                    JOIN kb_modules m ON m.id=v.kb_module_id AND m.id=d.module_id
                    WHERE d.job_id=background_jobs.id AND d.tenant_id=background_jobs.tenant_id AND m.tenant_id=background_jobs.tenant_id
                        AND v.ingestion_job_id=background_jobs.id AND v.ingestion_status='ready'));
            """, Guid.Empty, 0, [], ct);
        var now = clock.GetUtcNow();
        // Interpolation below contains only fixed SQL aliases; all runtime values remain parameters.
        var claimSql = $"""
            SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
            ;WITH candidate AS (
                SELECT TOP (1) j.* FROM background_jobs j WITH (UPDLOCK,READPAST,ROWLOCK)
                WHERE ((j.status IN ('pending','retry_wait') AND j.next_run_at<=@now)
                    OR (j.status='running' AND j.lease_until<=@now AND NOT(j.kind='meta_send' AND j.dispatch_started=1))) AND j.attempts<j.max_attempts
                    AND (@lane IS NULL OR j.kind=@lane OR (@lane='other' AND j.kind NOT IN ('agent_turn','meta_send')))
                    AND {DependencyReady("j")}
                    AND (j.conversation_id IS NULL OR NOT EXISTS (
                        SELECT 1 FROM background_jobs earlier
                        WHERE earlier.tenant_id=j.tenant_id AND earlier.conversation_id=j.conversation_id AND earlier.kind=j.kind
                            AND earlier.sequence<j.sequence AND earlier.status IN ('pending','retry_wait','running')
                            AND {DependencyReady("earlier")}))
                ORDER BY j.next_run_at,j.created_at,j.id
            )
            UPDATE candidate SET status='running', attempts=attempts+1, lease_owner=@worker,
                lease_until=@lease, fence=fence+1, updated_at=@now
            OUTPUT inserted.*;
            """;
        var jobs = await db.BackgroundJobs.FromSqlRaw(claimSql, new SqlParameter("@now", now), new SqlParameter("@worker", worker),
            new SqlParameter("@lease", now.AddSeconds(60)), new SqlParameter("@lane", (object?)lane ?? DBNull.Value))
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        var claimed = jobs.SingleOrDefault();
        if (claimed is not null && notifications is not null)
            await notifications.PublishJobAsync(claimed.TenantId, claimed.Id, ct);
        return claimed;
    }

    // The same eligibility rule must govern FIFO blockers, or a blocked image starves later messages.
    private static string DependencyReady(string alias) => $"""
        (({alias}.depends_on_job_id IS NULL AND NOT EXISTS(SELECT 1 FROM messages image
            WHERE image.id={alias}.message_id AND image.tenant_id={alias}.tenant_id AND image.content_type='image'))
        OR ({alias}.kind='meta_send' AND EXISTS(SELECT 1 FROM background_jobs parent
            JOIN messages text ON text.id=parent.message_id AND text.tenant_id=parent.tenant_id AND text.conversation_id=parent.conversation_id
            JOIN messages image ON image.id={alias}.message_id AND image.tenant_id={alias}.tenant_id AND image.conversation_id={alias}.conversation_id
            WHERE parent.id={alias}.depends_on_job_id AND parent.tenant_id={alias}.tenant_id
                AND parent.conversation_id={alias}.conversation_id AND parent.kind='meta_send'
                AND parent.sequence<{alias}.sequence AND parent.sequence=text.sequence AND {alias}.sequence=image.sequence
                AND parent.status='succeeded' AND text.delivery_status='sent' AND text.content_type='text' AND image.content_type='image')))
        """;

    private async Task<bool> MutateAsync(string sql, Guid id, long fence, SqlParameter[] parameters, CancellationToken ct)
    {
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var command = new SqlCommand("""
            SET NOCOUNT ON;
            DECLARE @changed TABLE(id UNIQUEIDENTIFIER,tenant_id UNIQUEIDENTIFIER,status NVARCHAR(32),correlation_id UNIQUEIDENTIFIER);
            """ + sql + MessageEventsSql + TerminalEventsSql + "SELECT tenant_id,id FROM @changed;", connection, transaction);
        command.Parameters.AddRange([new SqlParameter("@id", id), new SqlParameter("@fence", fence), new SqlParameter("@now", clock.GetUtcNow()), .. parameters]);
        var changes = new List<(Guid Tenant, Guid Job)>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) changes.Add((reader.GetGuid(0), reader.GetGuid(1)));
        await transaction.CommitAsync(ct);
        if (notifications is not null)
        {
            foreach (var change in changes) await notifications.PublishJobAsync(change.Tenant, change.Job, ct);
            foreach (var tenant in changes.Select(c => c.Tenant).Distinct()) await notifications.PublishAsync(tenant, ct);
        }
        return changes.Count > 0;
    }

    private async Task<bool> UpdateRunningAsync(Guid id, long fence, string assignments, SqlParameter[] parameters, CancellationToken ct, bool broadcast = false)
    {
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand($"UPDATE background_jobs SET {assignments},updated_at=@now OUTPUT inserted.tenant_id WHERE id=@id AND fence=@fence AND status='running' AND lease_until>@now", connection);
        command.Parameters.AddRange([new SqlParameter("@id", id), new SqlParameter("@fence", fence), new SqlParameter("@now", clock.GetUtcNow()), .. parameters]);
        var tenant = await command.ExecuteScalarAsync(ct);
        if (tenant is not Guid owner) return false;
        if (broadcast && notifications is not null) await notifications.PublishJobAsync(owner, id, ct);
        return true;
    }

    private const string TerminalEventsSql = """
        UPDATE v SET publish_job_id=NULL,updated_at=@now
        FROM kb_versions v JOIN background_jobs j ON j.id=v.publish_job_id
            JOIN @changed changed ON changed.id=j.id AND changed.tenant_id=j.tenant_id
        WHERE j.kind='kb_publish' AND changed.status='failed'
          AND NOT EXISTS(SELECT 1 FROM kb_publish_operations o WHERE o.job_id=j.id AND o.tenant_id=j.tenant_id AND o.applied_at IS NOT NULL);

        UPDATE v SET ingestion_status='failed',ingestion_error_code=j.error_code,updated_at=@now
        FROM kb_versions v JOIN kb_documents d ON d.version_id=v.id AND d.job_id=v.ingestion_job_id
            JOIN kb_modules m ON m.id=v.kb_module_id AND m.id=d.module_id
            JOIN background_jobs j ON j.id=d.job_id AND j.tenant_id=d.tenant_id AND j.tenant_id=m.tenant_id
            JOIN @changed changed ON changed.id=j.id AND changed.tenant_id=j.tenant_id
        WHERE j.kind='kb_ingestion' AND changed.status='failed' AND v.status='draft' AND v.deployed_at IS NULL
            AND v.ingestion_status='pending';
        INSERT INTO audit_logs(id,tenant_id,actor_id,actor_type,action,target_id,correlation_id,created_at)
        SELECT NEWID(),tenant_id,NULL,'system',CONCAT('job.',status),id,correlation_id,@now FROM @changed;
        INSERT INTO notifications(id,tenant_id,event_key,title,body,job_id,created_at)
        SELECT NEWID(),tenant_id,CONCAT('job:',CONVERT(NVARCHAR(36),id),':',status),
            CASE status WHEN 'succeeded' THEN N'Công việc đã hoàn tất' WHEN 'delivery_unknown' THEN N'Cần kiểm tra kết quả gửi' ELSE N'Công việc thất bại' END,
            CASE status WHEN 'succeeded' THEN N'Đã xử lý xong yêu cầu.' WHEN 'delivery_unknown' THEN N'Chưa xác định kết quả gửi. Hãy kiểm tra trước khi gửi lại.' ELSE N'Không thể hoàn tất yêu cầu. Xem trạng thái để biết thêm.' END,
            id,@now FROM @changed changed WHERE status IN ('succeeded','failed','delivery_unknown')
                AND (status<>'succeeded' OR NOT EXISTS(SELECT 1 FROM background_jobs j WHERE j.id=changed.id AND j.kind IN ('agent_turn','meta_send')));
        """;

    private const string MessageEventsSql = """
        UPDATE m SET delivery_status=CASE c.status WHEN 'succeeded' THEN 'sent' WHEN 'retry_wait' THEN 'retry' ELSE c.status END,
            revision=m.revision+1,updated_at=@now
        FROM messages m JOIN background_jobs j ON j.message_id=m.id AND j.tenant_id=m.tenant_id
            JOIN @changed c ON c.id=j.id WHERE j.kind='meta_send';
        DECLARE @conversations TABLE(id UNIQUEIDENTIFIER,tenant_id UNIQUEIDENTIFIER,revision BIGINT);
        UPDATE conv SET revision=conv.revision+1
            OUTPUT inserted.id,inserted.tenant_id,inserted.revision INTO @conversations
        FROM conversations conv WHERE EXISTS(SELECT 1 FROM background_jobs j JOIN @changed c ON j.id=c.id
            WHERE j.conversation_id=conv.id AND j.tenant_id=conv.tenant_id);
        INSERT INTO chat_events(id,tenant_id,conversation_id,revision,created_at)
            SELECT NEWID(),tenant_id,id,revision,@now FROM @conversations;
        """;
}
