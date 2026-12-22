-- PROGE cloud queue lease fields
-- Apply once to an existing D1 database after migration 0002_agent_and_settings.sql.
-- Fresh databases created from web/schema.sql do not need this migration.
ALTER TABLE applicants ADD COLUMN claimed_by TEXT;
ALTER TABLE applicants ADD COLUMN claimed_at TEXT;
ALTER TABLE applicants ADD COLUMN lease_until TEXT;
CREATE INDEX IF NOT EXISTS idx_applicants_claimable ON applicants(status, lease_until, created_at);
