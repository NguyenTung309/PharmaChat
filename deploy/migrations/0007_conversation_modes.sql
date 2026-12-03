IF COL_LENGTH('conversations','reply_mode') IS NULL
BEGIN
    ALTER TABLE conversations ADD reply_mode NVARCHAR(8) NOT NULL CONSTRAINT DF_conversation_reply_mode DEFAULT 'ai',
        mode_revision BIGINT NOT NULL CONSTRAINT DF_conversation_mode_revision DEFAULT 0,
        mode_changed_by UNIQUEIDENTIFIER NULL, mode_changed_at DATETIMEOFFSET NULL;
END;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name='CK_conversation_reply_mode')
    ALTER TABLE conversations ADD CONSTRAINT CK_conversation_reply_mode CHECK(reply_mode IN ('ai','human'));
IF COL_LENGTH('notifications','conversation_id') IS NULL
    ALTER TABLE notifications ADD conversation_id UNIQUEIDENTIFIER NULL;
