-- HCGF BFF Initial Schema Migration (0001_init.sql)
-- Single source of truth executed automatically by SQLiteStore via Go embed.FS
-- and tracked in schema_migrations.

CREATE TABLE IF NOT EXISTS sessions (
    token TEXT PRIMARY KEY,
    scope_id TEXT NOT NULL,
    created_at_ms INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS cloud_saves (
    scope_id TEXT PRIMARY KEY,
    version INTEGER NOT NULL,
    payload_base64 TEXT NOT NULL,
    updated_at_ms INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS guest_migrations (
    migration_id TEXT PRIMARY KEY,
    from_scope TEXT NOT NULL,
    to_scope TEXT NOT NULL,
    created_at_ms INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS migrated_guests (
    from_scope TEXT PRIMARY KEY,
    to_scope TEXT NOT NULL,
    migrated_at_ms INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS iap_orders (
    order_id TEXT PRIMARY KEY,
    client_order_id TEXT NOT NULL DEFAULT '',
    scope_id TEXT NOT NULL,
    product_id TEXT NOT NULL,
    store_id TEXT NOT NULL,
    protocol_family TEXT NOT NULL,
    receipt_token TEXT NOT NULL DEFAULT '',
    status TEXT NOT NULL,
    entitlement_id TEXT NOT NULL DEFAULT '',
    grant_item_id TEXT NOT NULL DEFAULT '',
    grant_amount INTEGER NOT NULL DEFAULT 0,
    price_usd REAL NOT NULL DEFAULT 0,
    currency TEXT NOT NULL DEFAULT 'USD',
    updated_at_ms INTEGER NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS idx_iap_receipt
    ON iap_orders(store_id, receipt_token)
    WHERE receipt_token != '';

CREATE TABLE IF NOT EXISTS entitlements (
    scope_id TEXT NOT NULL,
    entitlement_id TEXT NOT NULL,
    PRIMARY KEY (scope_id, entitlement_id)
);

CREATE TABLE IF NOT EXISTS wallets (
    scope_id TEXT NOT NULL,
    item_id TEXT NOT NULL,
    balance INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (scope_id, item_id)
);

CREATE TABLE IF NOT EXISTS revocations (
    revocation_id TEXT PRIMARY KEY,
    scope_id TEXT NOT NULL,
    order_id TEXT NOT NULL,
    created_at_ms INTEGER NOT NULL
);
