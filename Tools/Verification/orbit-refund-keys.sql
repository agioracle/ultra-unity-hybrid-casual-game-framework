-- Run on a consistent SQLite backup with sqlite3 -readonly -bail.
-- Only table + rowid, never player IDs, receipt tokens or webhook payloads.
-- Rowids locate records within this snapshot only. Never write them back.
WITH keys(table_name, record_rowid, value, max_length) AS (
    SELECT 'iap_orders', rowid, client_order_id, 153 FROM iap_orders
    WHERE client_order_id IS NOT ''
    UNION ALL
    SELECT 'revocations', rowid, revocation_id, 160 FROM revocations
)
SELECT table_name, record_rowid
FROM keys
WHERE typeof(value) <> 'text'
   OR length(value) NOT BETWEEN 1 AND max_length
   OR instr(value, char(0)) <> 0
   OR value GLOB '*[^a-zA-Z0-9_.:-]*'
ORDER BY table_name, record_rowid;
