-- Draft provenance is immutable; editing extracted text never rewrites the original upload.
ALTER TABLE kb_versions ADD source_version_id UNIQUEIDENTIFIER NULL, source_checksum VARCHAR(64) NULL,
    base_version_id UNIQUEIDENTIFIER NULL, updated_by UNIQUEIDENTIFIER NULL;
GO
ALTER TABLE kb_versions ADD CONSTRAINT uq_kb_version_group_id UNIQUE(kb_module_id,id);
ALTER TABLE kb_versions ADD CONSTRAINT fk_kb_draft_source
    FOREIGN KEY(kb_module_id,source_version_id) REFERENCES kb_versions(kb_module_id,id);
ALTER TABLE kb_versions ADD CONSTRAINT fk_kb_draft_base
    FOREIGN KEY(kb_module_id,base_version_id) REFERENCES kb_versions(kb_module_id,id);
ALTER TABLE kb_versions ADD CONSTRAINT ck_kb_draft_source
    CHECK ((source_version_id IS NULL AND source_checksum IS NULL)
        OR (source_version_id IS NOT NULL AND source_checksum IS NOT NULL AND LEN(source_checksum)=64));
GO
CREATE TRIGGER tr_kb_draft_source_immutable ON kb_versions AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON i.id=d.id
        WHERE ISNULL(CONVERT(VARCHAR(36),i.source_version_id),'')<>ISNULL(CONVERT(VARCHAR(36),d.source_version_id),'')
            OR ISNULL(i.source_checksum,'')<>ISNULL(d.source_checksum,'')
            OR ISNULL(CONVERT(VARCHAR(36),i.base_version_id),'')<>ISNULL(CONVERT(VARCHAR(36),d.base_version_id),''))
        THROW 51027,'Draft source is immutable.',1;
END;
