-- HCGF BFF Migration 0003: Monetization v2
-- Adds multi-item bundle grants, Family B precreate idempotency keys,
-- revocation entitlement metadata for client sync, and authoritative remote reward fulfillment.

ALTER TABLE iap_orders ADD COLUMN grants_json TEXT NOT NULL DEFAULT '';
ALTER TABLE iap_orders ADD COLUMN idempotency_key TEXT NOT NULL DEFAULT '';

CREATE UNIQUE INDEX IF NOT EXISTS idx_iap_idempotency
    ON iap_orders(scope_id, idempotency_key)
    WHERE idempotency_key != '';

ALTER TABLE revocations ADD COLUMN entitlement_id TEXT NOT NULL DEFAULT '';

CREATE TABLE IF NOT EXISTS authoritative_rewards (
    operation_id TEXT PRIMARY KEY,
    scope_id TEXT NOT NULL,
    source TEXT NOT NULL,
    grants_json TEXT NOT NULL,
    created_at_ms INTEGER NOT NULL
);
