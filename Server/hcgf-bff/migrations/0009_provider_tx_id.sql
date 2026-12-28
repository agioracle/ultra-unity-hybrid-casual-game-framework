ALTER TABLE iap_orders ADD COLUMN provider_transaction_id TEXT NOT NULL DEFAULT '';
CREATE UNIQUE INDEX IF NOT EXISTS idx_iap_provider_tx ON iap_orders(store_id, provider_transaction_id) WHERE provider_transaction_id != '';
