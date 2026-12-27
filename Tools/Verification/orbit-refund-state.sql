-- Run on a consistent backup with sqlite3 -readonly -bail.
-- Rowids belong to this snapshot only. No receipt or account data is returned.
SELECT 'revocations' AS source, r.rowid AS record_rowid
FROM revocations r LEFT JOIN iap_orders o
  ON o.order_id = r.order_id AND o.scope_id = r.scope_id
WHERE o.status IS NULL OR o.status NOT IN ('REFUNDED', 'CANCELLED')
   OR r.entitlement_id IS NULL
   OR (r.entitlement_id <> '' AND
       (o.status = 'CANCELLED' OR r.entitlement_id IS NOT o.entitlement_id))
UNION ALL
SELECT 'iap_orders', o.rowid
FROM iap_orders o
WHERE o.status IS NULL OR o.status NOT IN ('PENDING', 'PAID', 'REFUNDED', 'CANCELLED')
   OR (o.status IN ('REFUNDED', 'CANCELLED') AND NOT EXISTS (
       SELECT 1 FROM revocations r WHERE r.scope_id = o.scope_id AND r.order_id = o.order_id
   ))
ORDER BY source, record_rowid;
