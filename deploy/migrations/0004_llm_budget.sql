CREATE TABLE llm_monthly_budgets (
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    month_utc DATE NOT NULL,
    cap_usd DECIMAL(18,8) NOT NULL CHECK (cap_usd >= 0),
    spent_usd DECIMAL(18,8) NOT NULL DEFAULT 0 CHECK (spent_usd >= 0),
    reserved_usd DECIMAL(18,8) NOT NULL DEFAULT 0 CHECK (reserved_usd >= 0),
    CONSTRAINT pk_llm_monthly_budgets PRIMARY KEY (tenant_id, month_utc)
);
CREATE TABLE llm_budget_reservations (
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    request_id NVARCHAR(128) NOT NULL,
    month_utc DATE NOT NULL,
    maximum_usd DECIMAL(18,8) NOT NULL CHECK (maximum_usd > 0),
    status VARCHAR(16) NOT NULL CHECK (status IN ('held','settled','rejected')),
    created_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    CONSTRAINT pk_llm_budget_reservations PRIMARY KEY (tenant_id, request_id),
    CONSTRAINT fk_llm_reservation_month FOREIGN KEY (tenant_id, month_utc) REFERENCES llm_monthly_budgets(tenant_id, month_utc)
);
CREATE TABLE llm_usage_records (
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    request_id NVARCHAR(128) NOT NULL,
    reported_usd DECIMAL(18,8) NOT NULL CHECK (reported_usd >= 0),
    charged_usd DECIMAL(18,8) NOT NULL CHECK (charged_usd >= 0),
    is_estimated BIT NOT NULL,
    recorded_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    CONSTRAINT pk_llm_usage_records PRIMARY KEY (tenant_id, request_id),
    CONSTRAINT fk_llm_usage_reservation FOREIGN KEY (tenant_id, request_id) REFERENCES llm_budget_reservations(tenant_id, request_id)
);
