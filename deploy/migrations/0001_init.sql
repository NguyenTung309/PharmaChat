-- =============================================================
-- PharmaChat — Initial schema (SQL Server 2022)
-- Conventions:
--   snake_case identifiers
--   UNIQUEIDENTIFIER PK via NEWID()
--   DATETIMEOFFSET; created_at on every mutable table
--   tenant_id NOT NULL on every tenant-scoped table
--   Soft-delete via deleted_at on aggregate roots
-- =============================================================

SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;

-- ------------- Tenants & RBAC -------------

CREATE TABLE tenants (
    id              UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    slug            NVARCHAR(64) NOT NULL UNIQUE,
    display_name    NVARCHAR(256) NOT NULL,
    plan_name       NVARCHAR(32) NOT NULL DEFAULT 'free',
    is_active       BIT NOT NULL DEFAULT 1,
    settings_json   NVARCHAR(MAX) NOT NULL DEFAULT '{}',
    created_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at      DATETIMEOFFSET
);

CREATE TABLE users (
    id                  UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id           UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    display_name        NVARCHAR(256) NOT NULL,
    email               NVARCHAR(256) NOT NULL,
    phone_number        NVARCHAR(32),
    password_hash       NVARCHAR(MAX) NOT NULL,
    security_stamp      NVARCHAR(64),
    access_failed_count INT NOT NULL DEFAULT 0,
    lockout_end         DATETIMEOFFSET,
    is_active           BIT NOT NULL DEFAULT 1,
    last_login_at       DATETIMEOFFSET,
    created_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at          DATETIMEOFFSET,
    UNIQUE (tenant_id, email)
);
CREATE INDEX ix_users_tenant_created ON users (tenant_id, created_at DESC);

CREATE TABLE roles (
    id          UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id   UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    name        NVARCHAR(64) NOT NULL,
    description NVARCHAR(256),
    is_system   BIT NOT NULL DEFAULT 0,
    created_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at  DATETIMEOFFSET,
    UNIQUE (tenant_id, name)
);

CREATE TABLE permissions (
    id          UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    code        NVARCHAR(128) NOT NULL UNIQUE,
    description NVARCHAR(256),
    created_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at  DATETIMEOFFSET
);

CREATE TABLE role_permissions (
    role_id       UNIQUEIDENTIFIER NOT NULL REFERENCES roles(id) ON DELETE NO ACTION,
    permission_id UNIQUEIDENTIFIER NOT NULL REFERENCES permissions(id) ON DELETE NO ACTION,
    PRIMARY KEY (role_id, permission_id)
);

CREATE TABLE user_roles (
    user_id UNIQUEIDENTIFIER NOT NULL REFERENCES users(id) ON DELETE NO ACTION,
    role_id UNIQUEIDENTIFIER NOT NULL REFERENCES roles(id) ON DELETE NO ACTION,
    PRIMARY KEY (user_id, role_id)
);

-- ------------- Contacts -------------

CREATE TABLE contacts (
    id              UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id       UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    display_name    NVARCHAR(256) NOT NULL,
    phone           NVARCHAR(32),
    email           NVARCHAR(256),
    locale          NVARCHAR(16) NOT NULL DEFAULT 'vi-VN',
    lifetime_score  INT NOT NULL DEFAULT 0,
    meta_json       NVARCHAR(MAX) NOT NULL DEFAULT '{}',
    created_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at      DATETIMEOFFSET
);
CREATE INDEX ix_contacts_tenant_created ON contacts (tenant_id, created_at DESC);
CREATE INDEX ix_contacts_tenant_phone ON contacts (tenant_id, phone) WHERE phone IS NOT NULL;
CREATE INDEX ix_contacts_tenant_email ON contacts (tenant_id, email) WHERE email IS NOT NULL;

-- ------------- Conversations & Messages -------------

CREATE TABLE conversations (
    id                 UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id          UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    contact_id         UNIQUEIDENTIFIER REFERENCES contacts(id) ON DELETE NO ACTION,
    platform           NVARCHAR(32) NOT NULL,
    external_thread_id NVARCHAR(256) NOT NULL,
    status             NVARCHAR(32) NOT NULL DEFAULT 'open',
    last_message_at    DATETIMEOFFSET,
    created_at         DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at         DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at         DATETIMEOFFSET,
    UNIQUE (tenant_id, platform, external_thread_id)
);
CREATE INDEX ix_conv_tenant_status_last ON conversations (tenant_id, status, last_message_at DESC);
CREATE INDEX ix_conv_contact ON conversations (contact_id) WHERE contact_id IS NOT NULL;

-- IMMUTABLE message log — tracks sent_at (domain) + standard BaseEntity columns
CREATE TABLE messages (
    id              UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    conversation_id UNIQUEIDENTIFIER NOT NULL REFERENCES conversations(id) ON DELETE NO ACTION,
    tenant_id       UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    direction       NVARCHAR(8) NOT NULL,
    sender_type     NVARCHAR(16) NOT NULL,
    content         NVARCHAR(MAX) NOT NULL,
    content_type    NVARCHAR(32) NOT NULL DEFAULT 'text',
    metadata_json   NVARCHAR(MAX) NOT NULL DEFAULT '{}',
    sent_at         DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    created_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at      DATETIMEOFFSET
);
CREATE INDEX ix_msg_conv_sent ON messages (conversation_id, sent_at DESC);
CREATE INDEX ix_msg_tenant_sent ON messages (tenant_id, sent_at DESC);

-- ------------- Contact Memory (AI memory) -------------

CREATE TABLE contact_memories (
    id              UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id       UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    contact_id      UNIQUEIDENTIFIER NOT NULL REFERENCES contacts(id) ON DELETE NO ACTION,
    memory_type     NVARCHAR(32) NOT NULL,
    content         NVARCHAR(MAX) NOT NULL,
    embedding_json  NVARCHAR(MAX),
    confidence      DECIMAL(5,4) NOT NULL DEFAULT 1.0,
    source_msg_id   UNIQUEIDENTIFIER REFERENCES messages(id) ON DELETE NO ACTION,
    created_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at      DATETIMEOFFSET
);
CREATE INDEX ix_memories_tenant_contact ON contact_memories (tenant_id, contact_id, created_at DESC);
CREATE INDEX ix_memories_tenant_type ON contact_memories (tenant_id, memory_type);

-- ------------- Knowledge Base -------------

CREATE TABLE kb_modules (
    id          UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id   UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    code        NVARCHAR(64) NOT NULL,
    name        NVARCHAR(256) NOT NULL,
    description NVARCHAR(MAX),
    owner_role  NVARCHAR(64),
    status      NVARCHAR(32) NOT NULL DEFAULT 'active',
    created_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at  DATETIMEOFFSET,
    UNIQUE (tenant_id, code)
);

CREATE TABLE kb_versions (
    id             UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    kb_module_id   UNIQUEIDENTIFIER NOT NULL REFERENCES kb_modules(id) ON DELETE NO ACTION,
    version        INT NOT NULL,
    content_md     NVARCHAR(MAX) NOT NULL,
    embedding_json NVARCHAR(MAX),
    accuracy_score DECIMAL(5,4),
    status         NVARCHAR(32) NOT NULL DEFAULT 'draft',
    deployed_at    DATETIMEOFFSET,
    created_by     UNIQUEIDENTIFIER REFERENCES users(id) ON DELETE NO ACTION,
    created_at     DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at     DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at     DATETIMEOFFSET,
    UNIQUE (kb_module_id, version)
);
CREATE INDEX ix_kb_versions_module_ver ON kb_versions (kb_module_id, version DESC);

CREATE TABLE kb_test_cases (
    id              UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    kb_module_id    UNIQUEIDENTIFIER NOT NULL REFERENCES kb_modules(id) ON DELETE NO ACTION,
    question        NVARCHAR(MAX) NOT NULL,
    expected_answer NVARCHAR(MAX) NOT NULL,
    is_active       BIT NOT NULL DEFAULT 1,
    created_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at      DATETIMEOFFSET
);
CREATE INDEX ix_kb_test_module ON kb_test_cases (kb_module_id);

-- ------------- Compliance Logs -------------

CREATE TABLE compliance_logs (
    id              UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id       UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    conversation_id UNIQUEIDENTIFIER NOT NULL REFERENCES conversations(id) ON DELETE NO ACTION,
    message_id      UNIQUEIDENTIFIER REFERENCES messages(id) ON DELETE NO ACTION,
    rule_code       NVARCHAR(64) NOT NULL,
    action          NVARCHAR(32) NOT NULL,
    detail_json     NVARCHAR(MAX) NOT NULL DEFAULT '{}',
    created_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at      DATETIMEOFFSET
);
CREATE INDEX ix_compliance_tenant_created ON compliance_logs (tenant_id, created_at DESC);
CREATE INDEX ix_compliance_conversation ON compliance_logs (conversation_id);

-- ------------- Agent Sessions & Traces -------------

CREATE TABLE agent_sessions (
    id              UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id       UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    conversation_id UNIQUEIDENTIFIER REFERENCES conversations(id) ON DELETE NO ACTION,
    agent_code      NVARCHAR(64) NOT NULL,
    status          NVARCHAR(32) NOT NULL DEFAULT 'running',
    started_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    finished_at     DATETIMEOFFSET,
    created_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at      DATETIMEOFFSET
);
CREATE INDEX ix_agent_sessions_tenant ON agent_sessions (tenant_id, started_at DESC);
CREATE INDEX ix_agent_sessions_conv ON agent_sessions (conversation_id) WHERE conversation_id IS NOT NULL;

-- IMMUTABLE
CREATE TABLE agent_traces (
    id          UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    session_id  UNIQUEIDENTIFIER NOT NULL REFERENCES agent_sessions(id) ON DELETE NO ACTION,
    phase       NVARCHAR(32),
    input_text  NVARCHAR(MAX),
    output_text NVARCHAR(MAX),
    model_used  NVARCHAR(128),
    tokens_in   INT,
    tokens_out  INT,
    cost_usd    DECIMAL(18,6),
    latency_ms  INT,
    occurred_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    created_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at  DATETIMEOFFSET
);
CREATE INDEX ix_agent_traces_session ON agent_traces (session_id, occurred_at);

-- ------------- Meta Integration -------------

CREATE TABLE meta_configs (
    id              UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id       UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    app_id          NVARCHAR(128) NOT NULL,
    app_secret_enc  NVARCHAR(MAX),
    config_id       NVARCHAR(128),
    webhook_token   NVARCHAR(256),
    redirect_uri    NVARCHAR(512),
    created_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at      DATETIMEOFFSET,
    UNIQUE (tenant_id)
);

CREATE TABLE meta_connections (
    id                      UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id               UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    client_business_id      NVARCHAR(256) NOT NULL,
    system_user_id          NVARCHAR(256) NOT NULL,
    token_type              NVARCHAR(64) NOT NULL DEFAULT 'business_integration_system_user',
    access_token_enc        NVARCHAR(MAX) NOT NULL,
    granted_scopes_json     NVARCHAR(MAX) NOT NULL DEFAULT '[]',
    expires_at              DATETIMEOFFSET,
    data_access_expires_at  DATETIMEOFFSET,
    status                  NVARCHAR(32) NOT NULL DEFAULT 'active',
    last_error              NVARCHAR(512),
    last_validated_at       DATETIMEOFFSET,
    created_at              DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at              DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at              DATETIMEOFFSET
);
CREATE INDEX ix_meta_conn_tenant ON meta_connections (tenant_id);

CREATE TABLE meta_assets (
    id                UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id         UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    connection_id     UNIQUEIDENTIFIER NOT NULL REFERENCES meta_connections(id) ON DELETE NO ACTION,
    asset_type        NVARCHAR(32) NOT NULL,
    external_id       NVARCHAR(256) NOT NULL,
    name              NVARCHAR(256) NOT NULL,
    access_token_enc  NVARCHAR(MAX) NOT NULL,
    is_default        BIT NOT NULL DEFAULT 0,
    is_active         BIT NOT NULL DEFAULT 1,
    last_synced_at    DATETIMEOFFSET,
    created_at        DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at        DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at        DATETIMEOFFSET
);
CREATE INDEX ix_meta_assets_tenant ON meta_assets (tenant_id, asset_type);
CREATE INDEX ix_meta_assets_connection ON meta_assets (connection_id);

CREATE TABLE meta_oauth_states (
    id            UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id     UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    user_id       UNIQUEIDENTIFIER NOT NULL REFERENCES users(id) ON DELETE NO ACTION,
    state_hash    NVARCHAR(256) NOT NULL,
    expires_at    DATETIMEOFFSET NOT NULL,
    consumed_at   DATETIMEOFFSET,
    created_at    DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at    DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at    DATETIMEOFFSET
);

-- ------------- LLM & Embedding Config -------------

CREATE TABLE llm_configs (
    id                  UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id           UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    provider            NVARCHAR(32) NOT NULL,
    model_id            NVARCHAR(128) NOT NULL,
    api_key_encrypted   NVARCHAR(MAX) NOT NULL,
    base_url            NVARCHAR(512),
    max_tokens          INT NOT NULL DEFAULT 4096,
    temperature         DECIMAL(5,2) NOT NULL DEFAULT 0.7,
    is_active           BIT NOT NULL DEFAULT 1,
    created_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at          DATETIMEOFFSET
);
CREATE INDEX ix_llm_configs_tenant_active ON llm_configs (tenant_id, is_active);

CREATE TABLE embedding_configs (
    id                  UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id           UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    provider            NVARCHAR(32) NOT NULL,
    model_id            NVARCHAR(128) NOT NULL,
    api_key_encrypted   NVARCHAR(MAX) NOT NULL,
    base_url            NVARCHAR(512),
    dimension           INT NOT NULL DEFAULT 3072,
    is_active           BIT NOT NULL DEFAULT 1,
    created_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at          DATETIMEOFFSET
);
CREATE INDEX ix_embedding_configs_tenant_active ON embedding_configs (tenant_id, is_active);

-- =============================================================
-- Seed bootstrap permissions (idempotent)
-- =============================================================
MERGE INTO permissions AS target
USING (VALUES
    ('inbox.read',      'View unified inbox'),
    ('kb.read',         'Read Knowledge Base'),
    ('kb.write',        'Edit Knowledge Base'),
    ('kb.deploy',       'Deploy KB version'),
    ('agent.read',      'View agents'),
    ('agent.manage',    'Start / stop / configure agent'),
    ('ai_config.read',  'View AI configuration'),
    ('ai_config.write', 'Edit AI configuration'),
    ('admin.system',    'System administration'),
    ('admin.audit',     'View audit logs')
) AS source (code, description)
ON target.code = source.code
WHEN NOT MATCHED THEN
    INSERT (code, description) VALUES (source.code, source.description);

-- =============================================================
-- Seed default roles (idempotent per tenant)
-- =============================================================
-- Run after tenant creation:
-- INSERT INTO roles (id, tenant_id, name, description, is_system)
-- VALUES (NEWID(), @tenantId, 'Admin', 'System administrator', 1);
-- INSERT INTO roles (id, tenant_id, name, description, is_system)
-- VALUES (NEWID(), @tenantId, 'Sale', 'Sales staff', 1);

CREATE TABLE refresh_tokens (
    id                  UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    user_id             UNIQUEIDENTIFIER NOT NULL REFERENCES users(id) ON DELETE NO ACTION,
    token_hash          NVARCHAR(256) NOT NULL,
    expires_at          DATETIMEOFFSET NOT NULL,
    revoked_at          DATETIMEOFFSET NULL,
    replaced_by_token_hash   NVARCHAR(256) NULL,
    created_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at          DATETIMEOFFSET
);

CREATE UNIQUE INDEX IX_refresh_tokens_user_token ON refresh_tokens(user_id, token_hash);
CREATE INDEX IX_refresh_tokens_token_hash ON refresh_tokens(token_hash);

CREATE TABLE kb_suggestions (
    id                  UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    tenant_id           UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id) ON DELETE NO ACTION,
    module_code         NVARCHAR(64) NOT NULL,
    question            NVARCHAR(MAX) NOT NULL,
    suggested_answer    NVARCHAR(MAX) NOT NULL,
    frequency           INT NOT NULL DEFAULT 1,
    status              NVARCHAR(16) NOT NULL DEFAULT 'pending',
    reviewed_by         UNIQUEIDENTIFIER NULL REFERENCES users(id),
    reviewed_at         DATETIMEOFFSET NULL,
    created_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at          DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    deleted_at          DATETIMEOFFSET
);

CREATE INDEX IX_kb_suggestions_tenant_status ON kb_suggestions(tenant_id, status);
