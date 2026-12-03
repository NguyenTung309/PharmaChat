CREATE TABLE background_jobs (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    kind NVARCHAR(64) NOT NULL,
    dedupe_key NVARCHAR(128) NOT NULL,
    payload_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(payload_json)=1),
    status NVARCHAR(32) NOT NULL CHECK (status IN ('pending','running','retry_wait','succeeded','failed','delivery_unknown','suppressed')),
    attempts INT NOT NULL CHECK (attempts>=0),
    max_attempts INT NOT NULL CHECK (max_attempts BETWEEN 1 AND 10),
    next_run_at DATETIMEOFFSET NOT NULL,
    lease_until DATETIMEOFFSET NULL,
    lease_owner NVARCHAR(128) NULL,
    fence BIGINT NOT NULL,
    dispatch_started BIT NOT NULL,
    progress_phase NVARCHAR(64) NULL,
    completed_count INT NOT NULL CHECK (completed_count>=0),
    total_count INT NULL,
    error_code NVARCHAR(64) NULL,
    correlation_id UNIQUEIDENTIFIER NOT NULL,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_jobs_dedupe UNIQUE (tenant_id,kind,dedupe_key),
    CONSTRAINT uq_jobs_tenant_id UNIQUE (tenant_id,id),
    CONSTRAINT ck_job_counts CHECK (total_count IS NULL OR total_count>=completed_count),
    CONSTRAINT ck_job_lease CHECK (status<>'running' OR (lease_until IS NOT NULL AND lease_owner IS NOT NULL))
);
CREATE INDEX ix_jobs_pending ON background_jobs(status,next_run_at,created_at) INCLUDE (lease_until,attempts,max_attempts);
CREATE INDEX ix_jobs_tenant ON background_jobs(tenant_id,created_at DESC,id);

CREATE TABLE notifications (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    event_key NVARCHAR(160) NOT NULL,
    title NVARCHAR(256) NOT NULL,
    body NVARCHAR(1024) NOT NULL,
    job_id UNIQUEIDENTIFIER NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_notifications_event UNIQUE (tenant_id,event_key),
    CONSTRAINT uq_notifications_tenant_id UNIQUE (tenant_id,id),
    CONSTRAINT fk_notifications_job FOREIGN KEY (tenant_id,job_id) REFERENCES background_jobs(tenant_id,id)
);
CREATE INDEX ix_notifications_tenant ON notifications(tenant_id,created_at DESC,id);
CREATE TABLE notification_reads (
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    notification_id UNIQUEIDENTIFIER NOT NULL,
    user_id UNIQUEIDENTIFIER NOT NULL,
    read_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT pk_notification_reads PRIMARY KEY (tenant_id,notification_id,user_id),
    CONSTRAINT fk_notification_reads_notification FOREIGN KEY (tenant_id,notification_id) REFERENCES notifications(tenant_id,id),
    CONSTRAINT fk_notification_reads_user FOREIGN KEY (user_id) REFERENCES users(id)
);
CREATE TABLE audit_logs (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    actor_id UNIQUEIDENTIFIER NULL,
    actor_type NVARCHAR(16) NOT NULL,
    action NVARCHAR(64) NOT NULL,
    target_id UNIQUEIDENTIFIER NOT NULL,
    correlation_id UNIQUEIDENTIFIER NOT NULL,
    created_at DATETIMEOFFSET NOT NULL
);
CREATE INDEX ix_audit_tenant_target ON audit_logs(tenant_id,target_id,created_at DESC);
