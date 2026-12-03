-- Migration 0002: Add ExternalId to contacts (Messenger PSID ↔ contact identity)
-- Safe on existing DB: nullable column, no backfill required.
-- Unique index scoped to tenant_id to enforce one PSID per tenant.

ALTER TABLE contacts
ADD external_id NVARCHAR(256) NULL;

GO

CREATE UNIQUE INDEX ix_contacts_tenant_external_id
ON contacts (tenant_id, external_id)
WHERE external_id IS NOT NULL;
