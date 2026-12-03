-- Applied after 0008_ai_usage.sql. Legacy vectors are never marked verified.
ALTER TABLE kb_modules ADD active_version_id UNIQUEIDENTIFIER NULL;
-- Hash UTF-8 once on writes; retrieval reads 64 chars rather than every document body.
ALTER TABLE kb_versions ADD content_checksum AS
    CONVERT(VARCHAR(64),HASHBYTES('SHA2_256',CONVERT(VARCHAR(MAX),content_md COLLATE Latin1_General_100_BIN2_UTF8)),2) PERSISTED;
GO
;WITH ranked AS (
    SELECT v.id,v.kb_module_id,ROW_NUMBER() OVER(PARTITION BY v.kb_module_id ORDER BY v.deployed_at DESC,v.version DESC,v.id) AS rn
    FROM kb_versions v JOIN kb_modules m ON m.id=v.kb_module_id
    WHERE v.status='deployed' AND v.deleted_at IS NULL AND m.deleted_at IS NULL
)
UPDATE m SET active_version_id=r.id FROM kb_modules m JOIN ranked r ON r.kb_module_id=m.id AND r.rn=1;
UPDATE v SET status='archived' FROM kb_versions v JOIN kb_modules m ON m.id=v.kb_module_id
WHERE v.status='deployed' AND v.deleted_at IS NULL AND (m.active_version_id IS NULL OR m.active_version_id<>v.id);
CREATE UNIQUE INDEX ix_kb_versions_module_id_id ON kb_versions(kb_module_id,id);
ALTER TABLE kb_modules ADD CONSTRAINT fk_kb_module_active_version FOREIGN KEY(id,active_version_id) REFERENCES kb_versions(kb_module_id,id);
GO
CREATE TABLE embedding_generations (
    tenant_id UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id),
    generation_id UNIQUEIDENTIFIER NOT NULL,
    profile_id NVARCHAR(64) NOT NULL,
    collection_name VARCHAR(128) NOT NULL,
    dimension INT NOT NULL CHECK(dimension>0),
    config_revision VARCHAR(64) NOT NULL,
    source_hash VARCHAR(64) NOT NULL,
    operation_id UNIQUEIDENTIFIER NOT NULL,
    verified_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    PRIMARY KEY(tenant_id,generation_id), UNIQUE(tenant_id,operation_id), UNIQUE(collection_name)
);
CREATE TABLE embedding_active (
    tenant_id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY REFERENCES tenants(id),
    generation_id UNIQUEIDENTIFIER NOT NULL,
    FOREIGN KEY(tenant_id,generation_id) REFERENCES embedding_generations(tenant_id,generation_id)
);
CREATE TABLE embedding_manifests (
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    generation_id UNIQUEIDENTIFIER NOT NULL,
    kb_version_id UNIQUEIDENTIFIER NOT NULL REFERENCES kb_versions(id),
    module_code NVARCHAR(64) NOT NULL,
    content_hash VARCHAR(64) NOT NULL,
    chunk_hashes NVARCHAR(MAX) NOT NULL CHECK(ISJSON(chunk_hashes)=1),
    PRIMARY KEY(tenant_id,generation_id,kb_version_id),
    FOREIGN KEY(tenant_id,generation_id) REFERENCES embedding_generations(tenant_id,generation_id)
);
CREATE TABLE ai_provider_tests (
    tenant_id UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id),
    attempt_id UNIQUEIDENTIFIER NOT NULL,
    runtime_host VARCHAR(16) NOT NULL CHECK(runtime_host IN ('api','agent')),
    target VARCHAR(16) NOT NULL CHECK(target IN ('llm','embedding')),
    profile_id NVARCHAR(64) NOT NULL,
    config_revision VARCHAR(64) NOT NULL,
    tested_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    PRIMARY KEY(tenant_id,attempt_id)
);
