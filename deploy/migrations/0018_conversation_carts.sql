CREATE UNIQUE INDEX ix_conversations_tenant_id_id ON conversations(tenant_id,id);
CREATE TABLE conversation_carts (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id),
    conversation_id UNIQUEIDENTIFIER NOT NULL,
    revision BIGINT NOT NULL CHECK(revision>=0),
    recipient_name NVARCHAR(256) NULL,
    phone NVARCHAR(32) NULL,
    address NVARCHAR(1024) NULL,
    check_state VARCHAR(32) NOT NULL CHECK(check_state IN ('needs_validation','needs_customer_info','needs_fee_policy')),
    updated_at DATETIMEOFFSET NOT NULL,
    UNIQUE(tenant_id,conversation_id), UNIQUE(tenant_id,id),
    FOREIGN KEY(tenant_id,conversation_id) REFERENCES conversations(tenant_id,id)
);
CREATE TABLE conversation_cart_items (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    cart_id UNIQUEIDENTIFIER NOT NULL,
    product_code NVARCHAR(128) NOT NULL,
    normalized_code NVARCHAR(128) COLLATE Latin1_General_100_BIN2 NOT NULL,
    name NVARCHAR(512) NOT NULL,
    unit NVARCHAR(128) NOT NULL,
    price_vnd BIGINT NOT NULL CHECK(price_vnd>0),
    stock_quantity INT NOT NULL CHECK(stock_quantity>=0),
    quantity INT NOT NULL,
    module_id UNIQUEIDENTIFIER NOT NULL REFERENCES kb_modules(id),
    module_code NVARCHAR(64) NOT NULL,
    version_id UNIQUEIDENTIFIER NOT NULL REFERENCES kb_versions(id),
    generation_id UNIQUEIDENTIFIER NOT NULL,
    chunk_index INT NOT NULL CHECK(chunk_index>=0),
    content_hash VARCHAR(64) NOT NULL,
    chunk_hash VARCHAR(64) NOT NULL,
    row_hash VARCHAR(64) NOT NULL,
    UNIQUE(cart_id,normalized_code),
    CHECK(quantity>0 AND quantity<=stock_quantity),
    FOREIGN KEY(tenant_id,cart_id) REFERENCES conversation_carts(tenant_id,id),
    FOREIGN KEY(tenant_id,generation_id) REFERENCES embedding_generations(tenant_id,generation_id)
);
