CREATE UNIQUE INDEX ux_message_tenant_conversation_id ON messages(tenant_id,conversation_id,id);
CREATE TABLE sales_action_receipts (
 tenant_id UNIQUEIDENTIFIER NOT NULL,
 conversation_id UNIQUEIDENTIFIER NOT NULL,
 source_message_id UNIQUEIDENTIFIER NOT NULL,
 action_index INT NOT NULL CHECK(action_index=0),
 payload_hash VARCHAR(64) NOT NULL,
 result_revision BIGINT NOT NULL CHECK(result_revision>=0),
 outcome VARCHAR(32) NOT NULL,
 effective_text NVARCHAR(MAX) NOT NULL,
 created_at DATETIMEOFFSET NOT NULL,
 PRIMARY KEY(tenant_id,conversation_id,source_message_id,action_index),
 FOREIGN KEY(tenant_id,conversation_id,source_message_id) REFERENCES messages(tenant_id,conversation_id,id)
);
