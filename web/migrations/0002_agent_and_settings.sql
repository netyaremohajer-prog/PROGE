-- Apply to an existing D1 database created with the earlier PROGE schema.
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
CREATE INDEX IF NOT EXISTS idx_applicants_status_created
  ON applicants(status, created_at);
CREATE INDEX IF NOT EXISTS idx_agent_status_seen
  ON agent_status(last_seen);
