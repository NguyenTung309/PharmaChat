CREATE TABLE ai_usage_events (
    event_id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    attempt_id UNIQUEIDENTIFIER NOT NULL,
    created_at DATETIMEOFFSET NOT NULL,
    published_at DATETIMEOFFSET NULL
);

CREATE INDEX ix_ai_usage_events_pending ON ai_usage_events(created_at,event_id)
    INCLUDE(tenant_id,attempt_id) WHERE published_at IS NULL;
