PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS applicants (
  id TEXT PRIMARY KEY,
  full_name TEXT NOT NULL,
  city TEXT NOT NULL DEFAULT 'مشهد' CHECK(city IN ('مشهد','زاهدان')),
  national_id TEXT NOT NULL DEFAULT '',
  phone TEXT NOT NULL DEFAULT '',
  notes TEXT NOT NULL DEFAULT '',
  form_data TEXT NOT NULL DEFAULT '{}',
  status TEXT NOT NULL DEFAULT 'در انتظار',
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL DEFAULT '',
  claimed_by TEXT,
  claimed_at TEXT,
  lease_until TEXT
);
CREATE INDEX IF NOT EXISTS idx_applicants_status_created ON applicants(status, created_at);
CREATE INDEX IF NOT EXISTS idx_applicants_city_status ON applicants(city, status);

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
CREATE INDEX IF NOT EXISTS idx_agent_status_seen ON agent_status(last_seen);
CREATE INDEX IF NOT EXISTS idx_activity_log_created ON activity_log(created_at);

CREATE INDEX IF NOT EXISTS idx_applicants_claimable ON applicants(status, lease_until, created_at);

CREATE TABLE IF NOT EXISTS deleted_applicants (id TEXT PRIMARY KEY, deleted_at TEXT NOT NULL);
CREATE INDEX IF NOT EXISTS idx_deleted_applicants_time ON deleted_applicants(deleted_at);

CREATE TABLE IF NOT EXISTS auth_rate_limits (
  key TEXT PRIMARY KEY,
  window_started TEXT NOT NULL,
  failures INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS idx_auth_rate_limits_window ON auth_rate_limits(window_started);

CREATE TABLE IF NOT EXISTS applicant_documents (
  applicant_id TEXT PRIMARY KEY,
  object_key TEXT NOT NULL,
  file_name TEXT NOT NULL,
  content_type TEXT NOT NULL,
  file_size INTEGER NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_applicant_documents_updated ON applicant_documents(updated_at);
