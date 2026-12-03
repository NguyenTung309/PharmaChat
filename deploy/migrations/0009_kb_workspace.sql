-- Original bytes are stored outside webroot; SQL owns the tenant/version/job chain.
-- content_checksum is already persisted/computed by 0008_provider_generations.sql.
ALTER TABLE kb_versions ADD ingestion_status NVARCHAR(16) NULL, ingestion_job_id UNIQUEIDENTIFIER NULL,
    ingestion_error_code NVARCHAR(64) NULL;
GO
ALTER TABLE kb_versions ADD CONSTRAINT ck_kb_ingestion_status
    CHECK (ingestion_status IS NULL OR ingestion_status IN ('pending','ready','failed'));
ALTER TABLE kb_versions ADD CONSTRAINT fk_kb_ingestion_job
    FOREIGN KEY (ingestion_job_id) REFERENCES background_jobs(id);

CREATE TABLE kb_documents (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id),
    module_id UNIQUEIDENTIFIER NOT NULL REFERENCES kb_modules(id),
    version_id UNIQUEIDENTIFIER NOT NULL REFERENCES kb_versions(id),
    job_id UNIQUEIDENTIFIER NOT NULL REFERENCES background_jobs(id),
    request_id UNIQUEIDENTIFIER NOT NULL,
    storage_key NVARCHAR(32) NOT NULL,
    original_name NVARCHAR(255) NOT NULL,
    content_type NVARCHAR(128) NOT NULL,
    extension NVARCHAR(8) NOT NULL,
    size_bytes BIGINT NOT NULL CHECK (size_bytes>0 AND size_bytes<=10485760),
    sha256 NVARCHAR(64) NOT NULL,
    created_by UNIQUEIDENTIFIER NULL REFERENCES users(id),
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_kb_document_request UNIQUE (tenant_id,request_id),
    CONSTRAINT uq_kb_document_version UNIQUE (version_id),
    CONSTRAINT uq_kb_document_storage UNIQUE (tenant_id,storage_key)
);
-- deployed_at remains set when a published version is archived: it is the immutable history marker.
UPDATE kb_versions SET deployed_at=COALESCE(deployed_at,created_at) WHERE status='deployed';
GO
CREATE TRIGGER tr_kb_versions_published_immutable ON kb_versions AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON i.id=d.id WHERE d.deployed_at IS NOT NULL
        AND (CONVERT(VARBINARY(MAX),i.content_md)<>CONVERT(VARBINARY(MAX),d.content_md)
            OR i.kb_module_id<>d.kb_module_id OR i.version<>d.version OR i.deployed_at IS NULL OR i.status='draft'))
        THROW 51021,'Published knowledge is immutable.',1;
END;
