CREATE TABLE bank_settings (
    tenant_id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_bank_settings PRIMARY KEY,
    bank_bin VARCHAR(6) COLLATE Latin1_General_100_BIN2_UTF8 NOT NULL,
    bank_name NVARCHAR(128) NOT NULL,
    account_number VARCHAR(34) COLLATE Latin1_General_100_BIN2_UTF8 NOT NULL,
    account_name NVARCHAR(128) NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_bank_settings_tenant FOREIGN KEY (tenant_id) REFERENCES tenants(id),
    CONSTRAINT ck_bank_settings_bin CHECK (DATALENGTH(bank_bin)=6 AND bank_bin COLLATE Latin1_General_100_BIN2_UTF8 NOT LIKE '%[^0-9]%'),
    CONSTRAINT ck_bank_settings_account CHECK (DATALENGTH(account_number) BETWEEN 1 AND 34 AND account_number COLLATE Latin1_General_100_BIN2_UTF8 NOT LIKE '%[^0-9]%'),
    CONSTRAINT ck_bank_settings_bank_name CHECK (DATALENGTH(TRIM(bank_name)) BETWEEN 2 AND 256 AND DATALENGTH(bank_name)=DATALENGTH(TRIM(bank_name))),
    CONSTRAINT ck_bank_settings_account_name CHECK (DATALENGTH(TRIM(account_name)) BETWEEN 2 AND 256 AND DATALENGTH(account_name)=DATALENGTH(TRIM(account_name)))
);
