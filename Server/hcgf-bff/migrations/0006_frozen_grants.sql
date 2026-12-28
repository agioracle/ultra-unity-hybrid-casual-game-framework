-- NULL preserves legacy single-item orders written before frozen bundles.
-- An unreadable historical document must not prevent opening unrelated orders.
ALTER TABLE iap_orders ADD COLUMN grant_count INTEGER;
UPDATE iap_orders SET grant_count = CASE
    WHEN json_valid(grants_json) THEN json_array_length(grants_json)
    ELSE -1
END WHERE grants_json <> '';
