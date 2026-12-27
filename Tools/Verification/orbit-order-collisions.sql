-- Run on a closed, complete SQLite snapshot. Never expose player or payment IDs.
-- A receipt may refer to the same order by both names. UNION counts it once.
WITH keys(record_id, owner, kind, token) AS (
    SELECT rowid, scope_id, 'order', order_id FROM iap_orders
    UNION
    SELECT rowid, scope_id, 'order', client_order_id FROM iap_orders
    WHERE client_order_id != ''
    UNION
    SELECT rowid, scope_id, 'precreate', idempotency_key FROM iap_orders
    WHERE idempotency_key != ''
), uses AS (
    SELECT record_id, kind, count(*) OVER (PARTITION BY owner, kind, token) AS n
    FROM keys
)
SELECT DISTINCT kind, record_id FROM uses WHERE n > 1 ORDER BY kind, record_id;
