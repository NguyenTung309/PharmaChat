ALTER TABLE kb_versions ADD publish_job_id UNIQUEIDENTIFIER NULL REFERENCES background_jobs(id);
GO
CREATE TABLE kb_publish_operations (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL REFERENCES tenants(id),
    request_id UNIQUEIDENTIFIER NOT NULL,
    job_id UNIQUEIDENTIFIER NOT NULL,
    version_id UNIQUEIDENTIFIER NOT NULL REFERENCES kb_versions(id),
    module_id UNIQUEIDENTIFIER NOT NULL REFERENCES kb_modules(id),
    expected_active_version_id UNIQUEIDENTIFIER NULL,
    content_md NVARCHAR(MAX) NOT NULL,
    content_checksum VARCHAR(64) NOT NULL,
    module_code NVARCHAR(64) NOT NULL,
    generation_json NVARCHAR(MAX) NOT NULL CHECK(ISJSON(generation_json)=1),
    actor_id UNIQUEIDENTIFIER NULL,
    created_at DATETIMEOFFSET NOT NULL,
    applied_at DATETIMEOFFSET NULL,
    UNIQUE(tenant_id,request_id), UNIQUE(tenant_id,job_id),
    FOREIGN KEY(tenant_id,job_id) REFERENCES background_jobs(tenant_id,id)
);
CREATE INDEX ix_kb_publish_version ON kb_publish_operations(tenant_id,version_id,created_at DESC);
GO
CREATE TRIGGER tr_kb_publish_snapshot_immutable ON kb_publish_operations AFTER UPDATE,DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.id=d.id WHERE i.id IS NULL
        OR i.tenant_id<>d.tenant_id OR i.request_id<>d.request_id OR i.job_id<>d.job_id
        OR i.version_id<>d.version_id OR i.module_id<>d.module_id
        OR ISNULL(CONVERT(VARCHAR(36),i.expected_active_version_id),'')<>ISNULL(CONVERT(VARCHAR(36),d.expected_active_version_id),'')
        OR CONVERT(VARBINARY(MAX),i.content_md)<>CONVERT(VARBINARY(MAX),d.content_md)
        OR i.content_checksum<>d.content_checksum OR i.module_code<>d.module_code
        OR CONVERT(VARBINARY(MAX),i.generation_json)<>CONVERT(VARBINARY(MAX),d.generation_json)
        OR ISNULL(CONVERT(VARCHAR(36),i.actor_id),'')<>ISNULL(CONVERT(VARCHAR(36),d.actor_id),'')
        OR i.created_at<>d.created_at OR (d.applied_at IS NOT NULL AND (i.applied_at IS NULL OR i.applied_at<>d.applied_at)))
        THROW 51022,'Publish operation snapshot is immutable.',1;
END;
GO
CREATE TRIGGER tr_kb_versions_publish_locked ON kb_versions AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM deleted d JOIN inserted i ON i.id=d.id WHERE d.publish_job_id IS NOT NULL
        AND (CONVERT(VARBINARY(MAX),i.content_md)<>CONVERT(VARBINARY(MAX),d.content_md)
            OR i.kb_module_id<>d.kb_module_id OR i.version<>d.version))
        THROW 51023,'Publishing knowledge is locked.',1;
END;
