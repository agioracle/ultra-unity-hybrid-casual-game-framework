-- Existing pending orders must remain reconcilable, including legacy duplicates.
CREATE INDEX IF NOT EXISTS idx_iap_pending_entitlement
    ON iap_orders(scope_id, entitlement_id)
    WHERE status = 'PENDING';
