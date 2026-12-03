ALTER TABLE kb_publish_operations ADD action NVARCHAR(16) NOT NULL
    CONSTRAINT df_kb_publish_action DEFAULT 'deploy'
    CONSTRAINT ck_kb_publish_action CHECK(action IN ('deploy','restore'));
ALTER TABLE embedding_manifests ADD collection_name NVARCHAR(200) NULL;
-- T07-D left the completed publish job on historical versions; it is no longer an active lock.
UPDATE v SET publish_job_id=NULL
FROM kb_versions v JOIN kb_modules m ON m.id=v.kb_module_id
  JOIN background_jobs j ON j.id=v.publish_job_id AND j.tenant_id=m.tenant_id
WHERE v.deployed_at IS NOT NULL AND (j.status IN ('succeeded','failed')
    OR EXISTS(SELECT 1 FROM kb_publish_operations o WHERE o.job_id=j.id AND o.tenant_id=j.tenant_id AND o.applied_at IS NOT NULL));
GO
CREATE TRIGGER tr_kb_publish_action_immutable ON kb_publish_operations AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM inserted i JOIN deleted d ON d.id=i.id WHERE i.action<>d.action)
        THROW 51026,'Publish action is immutable.',1;
END;
GO
CREATE TABLE kb_publish_artifacts (
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    operation_id UNIQUEIDENTIFIER NOT NULL REFERENCES kb_publish_operations(id),
    fence BIGINT NOT NULL,
    collection_name NVARCHAR(200) NOT NULL UNIQUE,
    state NVARCHAR(16) NOT NULL DEFAULT 'staged' CHECK(state IN ('staged','published','retired')),
    created_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    next_cleanup_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    cleaned_at DATETIMEOFFSET NULL,
    cleanup_error NVARCHAR(64) NULL,
    PRIMARY KEY(tenant_id,operation_id,fence)
);
CREATE INDEX ix_kb_artifacts_cleanup ON kb_publish_artifacts(state,next_cleanup_at);
