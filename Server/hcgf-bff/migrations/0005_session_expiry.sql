-- Support bounded expiry sweeps without scanning active sessions on every login.
CREATE INDEX IF NOT EXISTS sessions_by_created_at ON sessions(created_at_ms);
