CREATE TABLE IF NOT EXISTS applicant_documents (
  applicant_id TEXT PRIMARY KEY,
  object_key TEXT NOT NULL,
  file_name TEXT NOT NULL,
  content_type TEXT NOT NULL,
  file_size INTEGER NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_applicant_documents_updated ON applicant_documents(updated_at);
