-- PROGE cloud queue lease fields
-- Apply once to the production D1 database before deploying the Worker.
ALTER TABLE applicants ADD COLUMN claimed_by TEXT;
ALTER TABLE applicants ADD COLUMN claimed_at TEXT;
ALTER TABLE applicants ADD COLUMN lease_until TEXT;
CREATE INDEX IF NOT EXISTS idx_applicants_claimable ON applicants(status, lease_until, created_at);
