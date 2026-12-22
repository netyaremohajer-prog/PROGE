-- Cross-client deletion tombstones for two-way synchronization.
CREATE TABLE IF NOT EXISTS deleted_applicants (id TEXT PRIMARY KEY, deleted_at TEXT NOT NULL);
CREATE INDEX IF NOT EXISTS idx_deleted_applicants_time ON deleted_applicants(deleted_at);
