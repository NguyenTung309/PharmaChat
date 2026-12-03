-- Existing accounts must rotate their credential once. New application-created
-- users explicitly supply their rotation flag; bootstrap accounts always require it.
IF COL_LENGTH('dbo.users', 'must_change_password') IS NULL
    ALTER TABLE dbo.users ADD must_change_password BIT NOT NULL
        CONSTRAINT df_users_must_change_password DEFAULT (1) WITH VALUES;
