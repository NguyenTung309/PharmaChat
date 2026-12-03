CREATE TABLE ai_usage_attempts (
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    attempt_id UNIQUEIDENTIFIER NOT NULL,
    logical_operation_id UNIQUEIDENTIFIER NULL,
    attempt_number INT NULL CHECK (attempt_number > 0),
    kind VARCHAR(16) NOT NULL CHECK (kind IN ('llm','embedding')),
    purpose VARCHAR(32) NULL CHECK (purpose IN ('sales_chat','self_learning','provider_test','rag_query','kb_processing','embedding_reindex')),
    origin VARCHAR(16) NOT NULL CHECK (origin IN ('runtime','legacy')),
    provider NVARCHAR(128) NULL,
    model NVARCHAR(256) NULL,
    runtime_host VARCHAR(16) NULL CHECK (runtime_host IN ('api','agent')),
    config_revision VARCHAR(64) NULL,
    pricing_revision VARCHAR(64) NULL,
    embedding_generation_id UNIQUEIDENTIFIER NULL,
    conversation_id UNIQUEIDENTIFIER NULL,
    message_id UNIQUEIDENTIFIER NULL,
    job_id UNIQUEIDENTIFIER NULL,
    kb_version_id UNIQUEIDENTIFIER NULL,
    budget_request_id NVARCHAR(128) NULL,
    budget_maximum_usd DECIMAL(18,8) NULL CHECK (budget_maximum_usd > 0),
    started_at DATETIMEOFFSET NOT NULL,
    dispatch_started_at DATETIMEOFFSET NULL,
    completed_at DATETIMEOFFSET NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    outcome VARCHAR(16) NOT NULL CHECK (outcome IN ('started','succeeded','failed','unknown')),
    cost_quality VARCHAR(16) NOT NULL CHECK (cost_quality IN ('pending','usage_priced','estimated','unknown','legacy')),
    input_tokens BIGINT NULL CHECK (input_tokens >= 0),
    output_tokens BIGINT NULL CHECK (output_tokens >= 0),
    cached_input_tokens BIGINT NULL CHECK (cached_input_tokens >= 0),
    input_rate_usd DECIMAL(28,16) NULL CHECK (input_rate_usd >= 0),
    output_rate_usd DECIMAL(28,16) NULL CHECK (output_rate_usd >= 0),
    cached_input_rate_usd DECIMAL(28,16) NULL CHECK (cached_input_rate_usd >= 0),
    calculated_usd DECIMAL(28,12) NULL CHECK (calculated_usd >= 0),
    error_code VARCHAR(64) NULL,
    provider_request_id VARCHAR(128) NULL,
    legacy_request_id NVARCHAR(128) NULL,
    legacy_is_estimated BIT NULL,
    start_hash BINARY(32) NULL,
    completion_hash BINARY(32) NULL,
    CONSTRAINT pk_ai_usage_attempts PRIMARY KEY (tenant_id,attempt_id),
    CONSTRAINT ck_ai_usage_cached CHECK (cached_input_tokens IS NULL OR (input_tokens IS NOT NULL AND cached_input_tokens <= input_tokens)),
    CONSTRAINT ck_ai_usage_runtime CHECK (origin='legacy' OR
        (logical_operation_id IS NOT NULL AND attempt_number IS NOT NULL AND purpose IS NOT NULL
         AND provider IS NOT NULL AND model IS NOT NULL AND runtime_host IS NOT NULL AND start_hash IS NOT NULL))
);
CREATE INDEX ix_ai_usage_time ON ai_usage_attempts(tenant_id,started_at DESC,attempt_id DESC);
CREATE INDEX ix_ai_usage_purpose_model_time ON ai_usage_attempts(tenant_id,purpose,model,started_at DESC);
CREATE UNIQUE INDEX uq_ai_usage_legacy ON ai_usage_attempts(tenant_id,legacy_request_id) WHERE legacy_request_id IS NOT NULL;
CREATE UNIQUE INDEX uq_ai_usage_budget ON ai_usage_attempts(tenant_id,budget_request_id) WHERE budget_request_id IS NOT NULL;

-- Historical reported cost is distinct from T02's conservative budget charge.
INSERT INTO ai_usage_attempts(tenant_id,attempt_id,kind,origin,started_at,completed_at,updated_at,
    outcome,cost_quality,calculated_usd,legacy_request_id,legacy_is_estimated)
SELECT u.tenant_id,NEWID(),'llm','legacy',u.recorded_at,u.recorded_at,u.recorded_at,
    'unknown','legacy',CASE WHEN u.reported_usd=0 AND u.is_estimated=1 THEN NULL ELSE u.reported_usd END,
    u.request_id,u.is_estimated
FROM llm_usage_records u
WHERE NOT EXISTS(SELECT 1 FROM ai_usage_attempts a WHERE a.tenant_id=u.tenant_id
    AND (a.legacy_request_id=u.request_id OR a.budget_request_id=u.request_id));
