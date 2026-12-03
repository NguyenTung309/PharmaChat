DECLARE @state_check sysname;
SELECT @state_check=cc.name FROM sys.check_constraints cc
WHERE cc.parent_object_id=OBJECT_ID('conversation_carts')
AND cc.parent_column_id=COLUMNPROPERTY(OBJECT_ID('conversation_carts'),'check_state','ColumnId');
IF @state_check IS NOT NULL
BEGIN
 DECLARE @drop_sql NVARCHAR(MAX)='ALTER TABLE conversation_carts DROP CONSTRAINT '+QUOTENAME(@state_check);
 EXEC(@drop_sql);
END;
ALTER TABLE conversation_carts ADD CONSTRAINT ck_cart_check_state CHECK(check_state IN
('needs_validation','needs_customer_info','needs_fee_policy','needs_confirmation','needs_staff_review','checkout_checked'));
ALTER TABLE conversation_carts ADD
 check_reason VARCHAR(64) NULL,
 fee_vnd BIGINT NULL CHECK(fee_vnd>=0),
 discount_vnd BIGINT NULL CHECK(discount_vnd>=0),
 quoted_total_vnd BIGINT NULL CHECK(quoted_total_vnd>0),
 fee_policy_json NVARCHAR(MAX) NULL,
 quote_revision BIGINT NOT NULL DEFAULT(0) CHECK(quote_revision>=0),
 quote_fingerprint VARCHAR(64) NULL,
 quote_cart_revision BIGINT NULL CHECK(quote_cart_revision>=0),
 quote_mode_revision BIGINT NULL CHECK(quote_mode_revision>=0),
 quote_message_id UNIQUEIDENTIFIER NULL,
 quote_sent_inbound_floor BIGINT NULL CHECK(quote_sent_inbound_floor>=0);
GO
ALTER TABLE conversation_carts ADD CONSTRAINT fk_cart_quote_message
 FOREIGN KEY(tenant_id,conversation_id,quote_message_id) REFERENCES messages(tenant_id,conversation_id,id);
ALTER TABLE conversation_carts ADD CONSTRAINT ck_cart_quote_floor CHECK(quote_sent_inbound_floor IS NULL OR quote_message_id IS NOT NULL);
