package store

import (
	"database/sql"
	"strings"
	"sync"
	"time"

	_ "modernc.org/sqlite"
)

// SQLiteStore provides crash-safe durable persistence for the standard HCGF BFF
// using pure-Go modernc.org/sqlite (zero CGO requirement).
type SQLiteStore struct {
	db      *sql.DB
	mu      sync.Mutex
	catalog map[string]ProductCatalogItem
}

func NewSQLiteStore(dsn string) (*SQLiteStore, error) {
	if strings.TrimSpace(dsn) == "" {
		return nil, ErrInvalidArgument
	}
	db, err := sql.Open("sqlite", dsn)
	if err != nil {
		return nil, err
	}
	db.SetMaxOpenConns(1)
	if err := initSQLiteSchema(db); err != nil {
		_ = db.Close()
		return nil, err
	}
	return &SQLiteStore{db: db, catalog: defaultCatalog()}, nil
}

func initSQLiteSchema(db *sql.DB) error {
	stmts := []string{
		`PRAGMA journal_mode=WAL;`,
		`CREATE TABLE IF NOT EXISTS sessions (
			token TEXT PRIMARY KEY,
			scope_id TEXT NOT NULL,
			created_at_ms INTEGER NOT NULL
		);`,
		`CREATE TABLE IF NOT EXISTS cloud_saves (
			scope_id TEXT PRIMARY KEY,
			version INTEGER NOT NULL,
			payload_base64 TEXT NOT NULL,
			updated_at_ms INTEGER NOT NULL
		);`,
		`CREATE TABLE IF NOT EXISTS guest_migrations (
			migration_id TEXT PRIMARY KEY,
			from_scope TEXT NOT NULL,
			to_scope TEXT NOT NULL,
			created_at_ms INTEGER NOT NULL
		);`,
		`CREATE TABLE IF NOT EXISTS iap_orders (
			order_id TEXT PRIMARY KEY,
			scope_id TEXT NOT NULL,
			product_id TEXT NOT NULL,
			store_id TEXT NOT NULL,
			protocol_family TEXT NOT NULL,
			receipt_token TEXT NOT NULL DEFAULT '',
			status TEXT NOT NULL,
			entitlement_id TEXT NOT NULL DEFAULT '',
			grant_item_id TEXT NOT NULL DEFAULT '',
			grant_amount INTEGER NOT NULL DEFAULT 0,
			updated_at_ms INTEGER NOT NULL
		);`,
		`CREATE UNIQUE INDEX IF NOT EXISTS idx_iap_receipt ON iap_orders(store_id, receipt_token) WHERE receipt_token != '';`,
		`CREATE TABLE IF NOT EXISTS entitlements (
			scope_id TEXT NOT NULL,
			entitlement_id TEXT NOT NULL,
			PRIMARY KEY (scope_id, entitlement_id)
		);`,
		`CREATE TABLE IF NOT EXISTS revocations (
			revocation_id TEXT PRIMARY KEY,
			scope_id TEXT NOT NULL,
			order_id TEXT NOT NULL,
			created_at_ms INTEGER NOT NULL
		);`,
	}
	for _, stmt := range stmts {
		if _, err := db.Exec(stmt); err != nil {
			return err
		}
	}
	return nil
}

func (s *SQLiteStore) Close() error {
	return s.db.Close()
}

func (s *SQLiteStore) IssueSession(scopeID string) (string, error) {
	scopeID = strings.TrimSpace(scopeID)
	if scopeID == "" {
		return "", ErrInvalidArgument
	}
	tok := "hcgf_" + randomHex(16)
	s.mu.Lock()
	defer s.mu.Unlock()
	_, err := s.db.Exec(`INSERT INTO sessions(token, scope_id, created_at_ms) VALUES (?, ?, ?)`, tok, scopeID, time.Now().UnixMilli())
	if err != nil {
		return "", err
	}
	return tok, nil
}

func (s *SQLiteStore) ResolveSession(token string) (string, bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	var scope string
	err := s.db.QueryRow(`SELECT scope_id FROM sessions WHERE token = ?`, token).Scan(&scope)
	if err != nil {
		return "", false
	}
	return scope, true
}

func (s *SQLiteStore) GetSave(scopeID string) (CloudSaveRecord, bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	var rec CloudSaveRecord
	err := s.db.QueryRow(
		`SELECT scope_id, version, payload_base64, updated_at_ms FROM cloud_saves WHERE scope_id = ?`,
		scopeID,
	).Scan(&rec.ScopeID, &rec.Version, &rec.PayloadBase64, &rec.UpdatedAtMs)
	if err != nil {
		return CloudSaveRecord{}, false
	}
	return rec, true
}

func (s *SQLiteStore) PutSaveCAS(scopeID string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error) {
	s.mu.Lock()
	defer s.mu.Unlock()

	tx, err := s.db.Begin()
	if err != nil {
		return CloudSaveRecord{}, err
	}
	defer func() { _ = tx.Rollback() }()

	var cur CloudSaveRecord
	err = tx.QueryRow(
		`SELECT scope_id, version, payload_base64, updated_at_ms FROM cloud_saves WHERE scope_id = ?`,
		scopeID,
	).Scan(&cur.ScopeID, &cur.Version, &cur.PayloadBase64, &cur.UpdatedAtMs)
	if err != nil && err != sql.ErrNoRows {
		return CloudSaveRecord{}, err
	}
	if cur.Version != expectedVersion {
		return cur, ErrVersionConflict
	}

	next := CloudSaveRecord{
		ScopeID:       scopeID,
		Version:       cur.Version + 1,
		PayloadBase64: payloadBase64,
		UpdatedAtMs:   time.Now().UnixMilli(),
	}
	_, err = tx.Exec(
		`INSERT INTO cloud_saves(scope_id, version, payload_base64, updated_at_ms) VALUES (?, ?, ?, ?)
		 ON CONFLICT(scope_id) DO UPDATE SET version = excluded.version, payload_base64 = excluded.payload_base64, updated_at_ms = excluded.updated_at_ms`,
		next.ScopeID, next.Version, next.PayloadBase64, next.UpdatedAtMs,
	)
	if err != nil {
		return CloudSaveRecord{}, err
	}
	if err := tx.Commit(); err != nil {
		return CloudSaveRecord{}, err
	}
	return next, nil
}

func (s *SQLiteStore) MigrateGuest(fromScope, toScope, migrationID string) error {
	if fromScope == "" || toScope == "" || migrationID == "" {
		return ErrInvalidArgument
	}
	if platformOf(fromScope) != platformOf(toScope) {
		return ErrCrossPlatform
	}
	s.mu.Lock()
	defer s.mu.Unlock()

	tx, err := s.db.Begin()
	if err != nil {
		return err
	}
	defer func() { _ = tx.Rollback() }()

	var exists int
	if err := tx.QueryRow(`SELECT COUNT(1) FROM guest_migrations WHERE migration_id = ?`, migrationID).Scan(&exists); err != nil {
		return err
	}
	if exists > 0 {
		return nil // idempotent replay
	}

	var srcPayload string
	var srcUpdated int64
	if err := tx.QueryRow(`SELECT payload_base64, updated_at_ms FROM cloud_saves WHERE scope_id = ?`, fromScope).Scan(&srcPayload, &srcUpdated); err == nil {
		_, _ = tx.Exec(
			`INSERT OR IGNORE INTO cloud_saves(scope_id, version, payload_base64, updated_at_ms) VALUES (?, 1, ?, ?)`,
			toScope, srcPayload, srcUpdated,
		)
	}

	_, err = tx.Exec(
		`INSERT OR IGNORE INTO entitlements(scope_id, entitlement_id)
		 SELECT ?, entitlement_id FROM entitlements WHERE scope_id = ?`,
		toScope, fromScope,
	)
	if err != nil {
		return err
	}
	if _, err := tx.Exec(
		`INSERT INTO guest_migrations(migration_id, from_scope, to_scope, created_at_ms) VALUES (?, ?, ?, ?)`,
		migrationID, fromScope, toScope, time.Now().UnixMilli(),
	); err != nil {
		return err
	}
	return tx.Commit()
}

func (s *SQLiteStore) VerifyReceiptFamilyA(scopeID, storeID, productID, receiptToken string) (*OrderRecord, error) {
	if scopeID == "" || storeID == "" || productID == "" || receiptToken == "" {
		return nil, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()

	var existing OrderRecord
	err := s.db.QueryRow(
		`SELECT order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, updated_at_ms
		 FROM iap_orders WHERE store_id = ? AND receipt_token = ?`,
		storeID, receiptToken,
	).Scan(&existing.OrderID, &existing.ScopeID, &existing.ProductID, &existing.StoreID, &existing.ProtocolFamily,
		&existing.ReceiptToken, &existing.Status, &existing.EntitlementID, &existing.GrantItemID, &existing.GrantAmount, &existing.UpdatedAtMs)
	if err == nil {
		return &existing, nil // idempotent replay
	}

	item, ok := s.catalog[productID]
	if !ok {
		return nil, ErrNotFound
	}
	rec := &OrderRecord{
		OrderID:        "ordA_" + randomHex(8),
		ScopeID:        scopeID,
		ProductID:      productID,
		StoreID:        storeID,
		ProtocolFamily: "ReceiptPull",
		ReceiptToken:   receiptToken,
		Status:         "PAID",
		EntitlementID:  item.EntitlementID,
		GrantItemID:    item.GrantItemID,
		GrantAmount:    item.GrantAmount,
		UpdatedAtMs:    time.Now().UnixMilli(),
	}

	tx, err := s.db.Begin()
	if err != nil {
		return nil, err
	}
	defer func() { _ = tx.Rollback() }()

	_, err = tx.Exec(
		`INSERT INTO iap_orders(order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, updated_at_ms)
		 VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`,
		rec.OrderID, rec.ScopeID, rec.ProductID, rec.StoreID, rec.ProtocolFamily, rec.ReceiptToken,
		rec.Status, rec.EntitlementID, rec.GrantItemID, rec.GrantAmount, rec.UpdatedAtMs,
	)
	if err != nil {
		return nil, err
	}
	if rec.EntitlementID != "" {
		if _, err := tx.Exec(`INSERT OR IGNORE INTO entitlements(scope_id, entitlement_id) VALUES (?, ?)`, scopeID, rec.EntitlementID); err != nil {
			return nil, err
		}
	}
	if err := tx.Commit(); err != nil {
		return nil, err
	}
	return rec, nil
}

func (s *SQLiteStore) PrecreateOrderFamilyB(scopeID, storeID, productID string) (*OrderRecord, error) {
	if scopeID == "" || storeID == "" || productID == "" {
		return nil, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	item, ok := s.catalog[productID]
	if !ok {
		return nil, ErrNotFound
	}
	rec := &OrderRecord{
		OrderID:        "ordB_" + randomHex(8),
		ScopeID:        scopeID,
		ProductID:      productID,
		StoreID:        storeID,
		ProtocolFamily: "OrderPrecreatePushPoll",
		Status:         "PENDING",
		EntitlementID:  item.EntitlementID,
		GrantItemID:    item.GrantItemID,
		GrantAmount:    item.GrantAmount,
		UpdatedAtMs:    time.Now().UnixMilli(),
	}
	_, err := s.db.Exec(
		`INSERT INTO iap_orders(order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, updated_at_ms)
		 VALUES (?, ?, ?, ?, ?, '', ?, ?, ?, ?, ?)`,
		rec.OrderID, rec.ScopeID, rec.ProductID, rec.StoreID, rec.ProtocolFamily,
		rec.Status, rec.EntitlementID, rec.GrantItemID, rec.GrantAmount, rec.UpdatedAtMs,
	)
	if err != nil {
		return nil, err
	}
	return rec, nil
}

func (s *SQLiteStore) ConfirmOrderPushFamilyB(orderID string) (*OrderRecord, error) {
	s.mu.Lock()
	defer s.mu.Unlock()

	tx, err := s.db.Begin()
	if err != nil {
		return nil, err
	}
	defer func() { _ = tx.Rollback() }()

	var rec OrderRecord
	err = tx.QueryRow(
		`SELECT order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, updated_at_ms
		 FROM iap_orders WHERE order_id = ?`,
		orderID,
	).Scan(&rec.OrderID, &rec.ScopeID, &rec.ProductID, &rec.StoreID, &rec.ProtocolFamily,
		&rec.ReceiptToken, &rec.Status, &rec.EntitlementID, &rec.GrantItemID, &rec.GrantAmount, &rec.UpdatedAtMs)
	if err != nil {
		return nil, ErrNotFound
	}
	if rec.Status == "PENDING" {
		rec.Status = "PAID"
		rec.UpdatedAtMs = time.Now().UnixMilli()
		if _, err := tx.Exec(`UPDATE iap_orders SET status = 'PAID', updated_at_ms = ? WHERE order_id = ?`, rec.UpdatedAtMs, rec.OrderID); err != nil {
			return nil, err
		}
		if rec.EntitlementID != "" {
			if _, err := tx.Exec(`INSERT OR IGNORE INTO entitlements(scope_id, entitlement_id) VALUES (?, ?)`, rec.ScopeID, rec.EntitlementID); err != nil {
				return nil, err
			}
		}
	}
	if err := tx.Commit(); err != nil {
		return nil, err
	}
	return &rec, nil
}

func (s *SQLiteStore) GetOrder(orderID string) (*OrderRecord, bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	var rec OrderRecord
	err := s.db.QueryRow(
		`SELECT order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, updated_at_ms
		 FROM iap_orders WHERE order_id = ?`,
		orderID,
	).Scan(&rec.OrderID, &rec.ScopeID, &rec.ProductID, &rec.StoreID, &rec.ProtocolFamily,
		&rec.ReceiptToken, &rec.Status, &rec.EntitlementID, &rec.GrantItemID, &rec.GrantAmount, &rec.UpdatedAtMs)
	if err != nil {
		return nil, false
	}
	return &rec, true
}

func (s *SQLiteStore) ProcessRefund(scopeID, orderID, revocationID string) (bool, error) {
	if scopeID == "" || orderID == "" || revocationID == "" {
		return false, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()

	tx, err := s.db.Begin()
	if err != nil {
		return false, err
	}
	defer func() { _ = tx.Rollback() }()

	var exists int
	if err := tx.QueryRow(`SELECT COUNT(1) FROM revocations WHERE revocation_id = ?`, revocationID).Scan(&exists); err != nil {
		return false, err
	}
	if exists > 0 {
		return false, nil // idempotent replay
	}

	var entID string
	err = tx.QueryRow(`SELECT entitlement_id FROM iap_orders WHERE order_id = ? AND scope_id = ?`, orderID, scopeID).Scan(&entID)
	if err != nil {
		return false, ErrNotFound
	}
	if _, err := tx.Exec(`UPDATE iap_orders SET status = 'REFUNDED', updated_at_ms = ? WHERE order_id = ?`, time.Now().UnixMilli(), orderID); err != nil {
		return false, err
	}
	if entID != "" {
		if _, err := tx.Exec(`DELETE FROM entitlements WHERE scope_id = ? AND entitlement_id = ?`, scopeID, entID); err != nil {
			return false, err
		}
	}
	if _, err := tx.Exec(`INSERT INTO revocations(revocation_id, scope_id, order_id, created_at_ms) VALUES (?, ?, ?, ?)`,
		revocationID, scopeID, orderID, time.Now().UnixMilli()); err != nil {
		return false, err
	}
	if err := tx.Commit(); err != nil {
		return false, err
	}
	return true, nil
}

func (s *SQLiteStore) HasEntitlement(scopeID, entitlementID string) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	var cnt int
	if err := s.db.QueryRow(`SELECT COUNT(1) FROM entitlements WHERE scope_id = ? AND entitlement_id = ?`, scopeID, entitlementID).Scan(&cnt); err != nil {
		return false
	}
	return cnt > 0
}
