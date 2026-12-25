-- HCGF BFF Migration 0002: Bucket-scoped Cloud Saves (Mode C/D isolation)
-- Migrates single-blob cloud_saves(scope_id) into composite-key cloud_saves_v2(scope_id, bucket)
-- preserving all existing rows under bucket = 'HotProgress'.

CREATE TABLE IF NOT EXISTS cloud_saves_v2 (
    scope_id TEXT NOT NULL,
    bucket TEXT NOT NULL DEFAULT 'HotProgress',
    version INTEGER NOT NULL,
    payload_base64 TEXT NOT NULL,
    updated_at_ms INTEGER NOT NULL,
    PRIMARY KEY (scope_id, bucket)
);

INSERT OR IGNORE INTO cloud_saves_v2(scope_id, bucket, version, payload_base64, updated_at_ms)
SELECT scope_id, 'HotProgress', version, payload_base64, updated_at_ms FROM cloud_saves;
