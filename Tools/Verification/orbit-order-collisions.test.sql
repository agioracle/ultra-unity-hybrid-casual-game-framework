-- From the repository root, run with sqlite3 -bail :memory: < this-file.
-- TEMP table shadows persistent data. No writes to any main schema.
CREATE TEMP TABLE iap_orders (
    scope_id TEXT, order_id TEXT PRIMARY KEY, client_order_id TEXT, idempotency_key TEXT
);
INSERT INTO temp.iap_orders VALUES
    ('a','1','shared',''), ('a','2','shared',''),
    ('b','3','shared',''), ('b','4','4','shared'),
    ('c','5','','x'), ('c','6','5','y'), ('c','7','6','z'),
    ('d','8','','p'), ('d','9','','p'), ('e','10','','p'),
    ('f','11','',''), ('f','12','',''), ('a','13','Shared','');
.mode list
.read Tools/Verification/orbit-order-collisions.sql
