ALTER TABLE conversations ADD page_id NVARCHAR(128) NULL, recipient_psid NVARCHAR(128) NULL,
    revision BIGINT NOT NULL CONSTRAINT df_conversation_revision DEFAULT 0;
ALTER TABLE messages ADD sequence BIGINT NULL, revision BIGINT NOT NULL CONSTRAINT df_message_revision DEFAULT 1,
    delivery_status NVARCHAR(32) NOT NULL CONSTRAINT df_message_delivery DEFAULT 'received',
    provider_message_id NVARCHAR(256) NULL, client_request_id UNIQUEIDENTIFIER NULL, reply_to_sequence BIGINT NULL;
GO
;WITH ordered AS (SELECT sequence, ROW_NUMBER() OVER(ORDER BY sent_at,created_at,id) AS n FROM messages)
UPDATE ordered SET sequence=n;
ALTER TABLE messages ALTER COLUMN sequence BIGINT NOT NULL;
CREATE SEQUENCE message_sequence AS BIGINT START WITH 1 INCREMENT BY 1;
DECLARE @next BIGINT=(SELECT ISNULL(MAX(sequence),0)+1 FROM messages);
EXEC('ALTER SEQUENCE message_sequence RESTART WITH '+@next);
ALTER TABLE messages ADD CONSTRAINT df_message_sequence DEFAULT (NEXT VALUE FOR message_sequence) FOR sequence;
-- Old rows have no provider receipt; retain them without claiming Meta accepted delivery.
UPDATE messages SET delivery_status='legacy' WHERE direction='out';
CREATE UNIQUE INDEX ux_message_sequence ON messages(sequence);
CREATE UNIQUE INDEX ux_message_request ON messages(tenant_id,conversation_id,client_request_id) WHERE client_request_id IS NOT NULL;
CREATE INDEX ix_message_history ON messages(tenant_id,conversation_id,sequence);
CREATE UNIQUE INDEX ux_messenger_identity ON conversations(tenant_id,page_id,recipient_psid) WHERE page_id IS NOT NULL AND recipient_psid IS NOT NULL;
ALTER TABLE background_jobs ADD conversation_id UNIQUEIDENTIFIER NULL, message_id UNIQUEIDENTIFIER NULL, sequence BIGINT NOT NULL CONSTRAINT df_job_sequence DEFAULT 0;
GO
CREATE INDEX ix_job_conversation ON background_jobs(tenant_id,conversation_id,kind,sequence,status);
CREATE TABLE inbound_events (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY, tenant_id UNIQUEIDENTIFIER NOT NULL,
    page_id NVARCHAR(128) NOT NULL, provider_message_id NVARCHAR(256) NOT NULL,
    conversation_id UNIQUEIDENTIFIER NOT NULL, message_id UNIQUEIDENTIFIER NOT NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT ux_inbound_receipt UNIQUE(tenant_id,page_id,provider_message_id)
);
CREATE TABLE chat_events (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY, tenant_id UNIQUEIDENTIFIER NOT NULL,
    conversation_id UNIQUEIDENTIFIER NOT NULL, revision BIGINT NOT NULL,
    created_at DATETIMEOFFSET NOT NULL, published_at DATETIMEOFFSET NULL
);
CREATE INDEX ix_chat_events_pending ON chat_events(created_at) INCLUDE(tenant_id,conversation_id,revision) WHERE published_at IS NULL;
