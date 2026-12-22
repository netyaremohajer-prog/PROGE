-- Apply only to an existing D1 database created with the original PROGE schema.
-- Do not run this after applying the current web/schema.sql to a fresh database.
ALTER TABLE applicants ADD COLUMN updated_at TEXT NOT NULL DEFAULT '';

CREATE TABLE IF NOT EXISTS app_settings (
  key TEXT PRIMARY KEY,
  value TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS agent_status (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  last_seen TEXT NOT NULL,
  status TEXT NOT NULL DEFAULT 'offline',
  details TEXT NOT NULL DEFAULT '{}'
);
CREATE TABLE IF NOT EXISTS activity_log (
  id TEXT PRIMARY KEY,
  applicant_id TEXT,
  action TEXT NOT NULL,
  details TEXT NOT NULL DEFAULT '',
  created_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_applicants_status_created ON applicants(status, created_at);
CREATE INDEX IF NOT EXISTS idx_applicants_city_status ON applicants(city, status);
CREATE INDEX IF NOT EXISTS idx_agent_status_seen ON agent_status(last_seen);
CREATE INDEX IF NOT EXISTS idx_activity_log_created ON activity_log(created_at);
