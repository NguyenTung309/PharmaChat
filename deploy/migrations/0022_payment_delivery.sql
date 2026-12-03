ALTER TABLE conversations ADD CONSTRAINT uq_conversations_tenant_id UNIQUE(tenant_id,id);
CREATE TABLE payment_image_assets (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    conversation_id UNIQUEIDENTIFIER NOT NULL,
    png VARBINARY(MAX) NOT NULL,
    sha256 VARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    width INT NOT NULL, height INT NOT NULL, created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_payment_image_owner UNIQUE(tenant_id,conversation_id,id),
    CONSTRAINT fk_payment_image_conversation FOREIGN KEY(tenant_id,conversation_id) REFERENCES conversations(tenant_id,id),
    CONSTRAINT ck_payment_image_size CHECK(DATALENGTH(png) BETWEEN 57 AND 1048576 AND width BETWEEN 1 AND 2048 AND height BETWEEN 1 AND 2048),
    CONSTRAINT ck_payment_image_hash CHECK(sha256=LOWER(CONVERT(VARCHAR(64),HASHBYTES('SHA2_256',png),2)))
);
ALTER TABLE messages ADD payment_image_id UNIQUEIDENTIFIER NULL;
ALTER TABLE background_jobs ADD depends_on_job_id UNIQUEIDENTIFIER NULL;
GO
ALTER TABLE messages ADD CONSTRAINT fk_message_payment_image FOREIGN KEY(tenant_id,conversation_id,payment_image_id)
    REFERENCES payment_image_assets(tenant_id,conversation_id,id);
ALTER TABLE background_jobs ADD CONSTRAINT fk_job_dependency FOREIGN KEY(tenant_id,depends_on_job_id) REFERENCES background_jobs(tenant_id,id);
ALTER TABLE background_jobs ADD CONSTRAINT ck_job_dependency CHECK(depends_on_job_id IS NULL OR (kind='meta_send' AND depends_on_job_id<>id));
GO
CREATE TRIGGER payment_image_immutable ON payment_image_assets AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    THROW 51000,'Payment images are immutable.',1;
END;
