CREATE TABLE orders (
 id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
 tenant_id UNIQUEIDENTIFIER NOT NULL, conversation_id UNIQUEIDENTIFIER NOT NULL,
 source_message_id UNIQUEIDENTIFIER NOT NULL, checkout_cart_revision BIGINT NOT NULL CHECK(checkout_cart_revision>0),
 code VARCHAR(28) COLLATE Latin1_General_100_BIN2 NOT NULL,
 snapshot_json NVARCHAR(MAX) NOT NULL CHECK(ISJSON(snapshot_json)=1),
 subtotal_vnd BIGINT NOT NULL CHECK(subtotal_vnd>=0), fee_vnd BIGINT NOT NULL CHECK(fee_vnd>=0),
 discount_vnd BIGINT NOT NULL CHECK(discount_vnd>=0), total_vnd BIGINT NOT NULL CHECK(total_vnd>0),
 instruction_message_id UNIQUEIDENTIFIER NOT NULL, created_sequence BIGINT NOT NULL,
 created_at DATETIMEOFFSET NOT NULL, payment_status VARCHAR(32) NOT NULL,
 report_source_message_id UNIQUEIDENTIFIER NULL, report_actor_id UNIQUEIDENTIFIER NULL,
 reported_at DATETIMEOFFSET NULL, reported_sequence BIGINT NULL,
 CONSTRAINT uq_order_tenant UNIQUE(tenant_id,id),
 CONSTRAINT uq_order_owner UNIQUE(tenant_id,conversation_id,id),
 CONSTRAINT uq_order_checkout UNIQUE(tenant_id,conversation_id,checkout_cart_revision),
 CONSTRAINT uq_order_source UNIQUE(tenant_id,conversation_id,source_message_id),
 CONSTRAINT uq_order_code UNIQUE(tenant_id,code),
 CONSTRAINT fk_order_conversation FOREIGN KEY(tenant_id,conversation_id) REFERENCES conversations(tenant_id,id),
 CONSTRAINT fk_order_source FOREIGN KEY(tenant_id,conversation_id,source_message_id) REFERENCES messages(tenant_id,conversation_id,id),
 CONSTRAINT fk_order_instruction FOREIGN KEY(tenant_id,conversation_id,instruction_message_id) REFERENCES messages(tenant_id,conversation_id,id),
 CONSTRAINT fk_order_report_source FOREIGN KEY(tenant_id,conversation_id,report_source_message_id) REFERENCES messages(tenant_id,conversation_id,id),
 CONSTRAINT ck_order_total CHECK(CONVERT(DECIMAL(38,0),total_vnd)=CONVERT(DECIMAL(38,0),subtotal_vnd)+fee_vnd-discount_vnd),
 CONSTRAINT ck_order_payment CHECK((payment_status='awaiting_payment' AND report_source_message_id IS NULL AND reported_at IS NULL AND reported_sequence IS NULL AND report_actor_id IS NULL)
 OR (payment_status='customer_reported_paid' AND report_source_message_id IS NOT NULL AND reported_at IS NOT NULL AND reported_sequence IS NOT NULL))
);
CREATE TABLE order_items (
 id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY, tenant_id UNIQUEIDENTIFIER NOT NULL, order_id UNIQUEIDENTIFIER NOT NULL,
 snapshot_json NVARCHAR(MAX) NOT NULL CHECK(ISJSON(snapshot_json)=1),
 FOREIGN KEY(tenant_id,order_id) REFERENCES orders(tenant_id,id)
);
CREATE TABLE order_events (
 id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY, tenant_id UNIQUEIDENTIFIER NOT NULL, conversation_id UNIQUEIDENTIFIER NOT NULL,
 order_id UNIQUEIDENTIFIER NOT NULL, kind VARCHAR(32) NOT NULL CHECK(kind IN ('awaiting_payment','customer_reported_paid')),
 source_message_id UNIQUEIDENTIFIER NOT NULL, actor_id UNIQUEIDENTIFIER NULL,
 sequence BIGINT NOT NULL, created_at DATETIMEOFFSET NOT NULL,
 UNIQUE(tenant_id,order_id,kind),
 FOREIGN KEY(tenant_id,conversation_id,order_id) REFERENCES orders(tenant_id,conversation_id,id),
 FOREIGN KEY(tenant_id,conversation_id,source_message_id) REFERENCES messages(tenant_id,conversation_id,id)
);
ALTER TABLE order_events ADD CONSTRAINT df_order_event_sequence DEFAULT (NEXT VALUE FOR message_sequence) FOR sequence;
ALTER TABLE sales_action_receipts ADD order_id UNIQUEIDENTIFIER NULL;
ALTER TABLE sales_action_receipts ADD CONSTRAINT fk_sales_receipt_order FOREIGN KEY(tenant_id,conversation_id,order_id) REFERENCES orders(tenant_id,conversation_id,id);
ALTER TABLE notifications ADD order_id UNIQUEIDENTIFIER NULL;
ALTER TABLE notifications ADD CONSTRAINT fk_notification_order FOREIGN KEY(tenant_id,conversation_id,order_id) REFERENCES orders(tenant_id,conversation_id,id);
GO
CREATE TRIGGER orders_snapshot_immutable ON orders AFTER UPDATE AS
BEGIN
 SET NOCOUNT ON;
 IF EXISTS(SELECT id,tenant_id,conversation_id,source_message_id,checkout_cart_revision,code,snapshot_json,subtotal_vnd,fee_vnd,discount_vnd,total_vnd,instruction_message_id,created_sequence,created_at FROM inserted
 EXCEPT SELECT id,tenant_id,conversation_id,source_message_id,checkout_cart_revision,code,snapshot_json,subtotal_vnd,fee_vnd,discount_vnd,total_vnd,instruction_message_id,created_sequence,created_at FROM deleted)
 OR EXISTS(SELECT 1 FROM deleted WHERE payment_status='customer_reported_paid')
 THROW 51000,'Order snapshots and accepted reports are immutable.',1;
END;
GO
CREATE TRIGGER order_items_immutable ON order_items AFTER UPDATE,DELETE AS
BEGIN
 SET NOCOUNT ON;
 THROW 51000,'Order items are immutable.',1;
END;
GO
CREATE TRIGGER order_events_immutable ON order_events AFTER UPDATE,DELETE AS
BEGIN
 SET NOCOUNT ON;
 THROW 51000,'Order events are immutable.',1;
END;
