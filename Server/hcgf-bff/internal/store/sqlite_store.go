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
	db              *sql.DB
	mu              sync.Mutex
	catalog         map[string]ProductCatalogItem
	receiptVerifier ReceiptVerifier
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

// SetReceiptVerifier configures the production Apple/Google store receipt verification callback.
func (s *SQLiteStore) SetReceiptVerifier(verifier ReceiptVerifier) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.receiptVerifier = verifier
}

func initSQLiteSchema(db *sql.DB) error {
	stmts := []string{
		`PRAGMA busy_timeout=5000;`,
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
		`CREATE TABLE IF NOT EXISTS migrated_guests (
			from_scope TEXT PRIMARY KEY,
			to_scope TEXT NOT NULL,
			migrated_at_ms INTEGER NOT NULL
		);`,
		`CREATE TABLE IF NOT EXISTS iap_orders (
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
		);`,
		`CREATE UNIQUE INDEX IF NOT EXISTS idx_iap_receipt ON iap_orders(store_id, receipt_token) WHERE receipt_token != '';`,
		`CREATE TABLE IF NOT EXISTS entitlements (
			scope_id TEXT NOT NULL,
			entitlement_id TEXT NOT NULL,
			PRIMARY KEY (scope_id, entitlement_id)
		);`,
		`CREATE TABLE IF NOT EXISTS wallets (
			scope_id TEXT NOT NULL,
			item_id TEXT NOT NULL,
			balance INTEGER NOT NULL DEFAULT 0,
			PRIMARY KEY (scope_id, item_id)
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
	var createdAt int64
	err := s.db.QueryRow(`SELECT scope_id, created_at_ms FROM sessions WHERE token = ?`, token).Scan(&scope, &createdAt)
	if err != nil {
		return "", false
	}
	if time.Now().UnixMilli()-createdAt > SessionTTLMs {
		_, _ = s.db.Exec(`DELETE FROM sessions WHERE token = ?`, token)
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
	fromScope = strings.TrimSpace(fromScope)
	toScope = strings.TrimSpace(toScope)
	migrationID = strings.TrimSpace(migrationID)
	if fromScope == "" || toScope == "" || migrationID == "" || fromScope == toScope {
		return ErrInvalidArgument
	}
	fromGame, fromPlat := gameAndPlatformOf(fromScope)
	toGame, toPlat := gameAndPlatformOf(toScope)
	if fromGame == "" || toGame == "" || fromGame != toGame || fromPlat != toPlat {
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

	var prevDst string
	err = tx.QueryRow(`SELECT to_scope FROM migrated_guests WHERE from_scope = ?`, fromScope).Scan(&prevDst)
	if err == nil {
		if prevDst != toScope {
			return ErrGuestMigrated
		}
		if _, err := tx.Exec(`INSERT OR IGNORE INTO guest_migrations(migration_id, from_scope, to_scope, created_at_ms) VALUES (?, ?, ?, ?)`,
			migrationID, fromScope, toScope, time.Now().UnixMilli()); err != nil {
			return err
		}
		return tx.Commit()
	} else if err != sql.ErrNoRows {
		return err
	}

	var srcPayload string
	var srcUpdated int64
	err = tx.QueryRow(`SELECT payload_base64, updated_at_ms FROM cloud_saves WHERE scope_id = ?`, fromScope).Scan(&srcPayload, &srcUpdated)
	if err == nil {
		if _, err := tx.Exec(
			`INSERT OR IGNORE INTO cloud_saves(scope_id, version, payload_base64, updated_at_ms) VALUES (?, 1, ?, ?)`,
			toScope, srcPayload, srcUpdated,
		); err != nil {
			return err
		}
		if _, err := tx.Exec(`DELETE FROM cloud_saves WHERE scope_id = ?`, fromScope); err != nil {
			return err
		}
	} else if err != sql.ErrNoRows {
		return err
	}

	if _, err := tx.Exec(
		`INSERT OR IGNORE INTO entitlements(scope_id, entitlement_id)
		 SELECT ?, entitlement_id FROM entitlements WHERE scope_id = ?`,
		toScope, fromScope,
	); err != nil {
		return err
	}
	if _, err := tx.Exec(`DELETE FROM entitlements WHERE scope_id = ?`, fromScope); err != nil {
		return err
	}

	if _, err := tx.Exec(
		`INSERT INTO wallets(scope_id, item_id, balance)
		 SELECT ?, item_id, balance FROM wallets WHERE scope_id = ?
		 ON CONFLICT(scope_id, item_id) DO UPDATE SET balance = wallets.balance + excluded.balance`,
		toScope, fromScope,
	); err != nil {
		return err
	}
	if _, err := tx.Exec(`DELETE FROM wallets WHERE scope_id = ?`, fromScope); err != nil {
		return err
	}
	if _, err := tx.Exec(`UPDATE iap_orders SET scope_id = ? WHERE scope_id = ?`, toScope, fromScope); err != nil {
		return err
	}

	now := time.Now().UnixMilli()
	if _, err := tx.Exec(
		`INSERT INTO migrated_guests(from_scope, to_scope, migrated_at_ms) VALUES (?, ?, ?)`,
		fromScope, toScope, now,
	); err != nil {
		return err
	}
	if _, err := tx.Exec(
		`INSERT INTO guest_migrations(migration_id, from_scope, to_scope, created_at_ms) VALUES (?, ?, ?, ?)`,
		migrationID, fromScope, toScope, now,
	); err != nil {
		return err
	}
	return tx.Commit()
}

func (s *SQLiteStore) VerifyReceiptFamilyA(scopeID, storeID, clientOrderID, productID, receiptToken string) (*OrderRecord, error) {
	if scopeID == "" || storeID == "" || productID == "" || receiptToken == "" {
		return nil, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()

	var existing OrderRecord
	err := s.db.QueryRow(
		`SELECT order_id, client_order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, price_usd, currency, updated_at_ms
		 FROM iap_orders WHERE store_id = ? AND receipt_token = ?`,
		storeID, receiptToken,
	).Scan(&existing.OrderID, &existing.ClientOrderID, &existing.ScopeID, &existing.ProductID, &existing.StoreID, &existing.ProtocolFamily,
		&existing.ReceiptToken, &existing.Status, &existing.EntitlementID, &existing.GrantItemID, &existing.GrantAmount,
		&existing.PriceUsd, &existing.Currency, &existing.UpdatedAtMs)
	if err == nil {
		if existing.ScopeID != scopeID {
			return nil, ErrDuplicateReceipt
		}
		return &existing, nil // idempotent same-owner replay
	} else if err != sql.ErrNoRows {
		return nil, err
	}

	item, ok := s.catalog[productID]
	if !ok {
		return nil, ErrNotFound
	}
	if s.receiptVerifier != nil {
		if err := s.receiptVerifier(storeID, productID, receiptToken); err != nil {
			return nil, ErrVerificationFailed
		}
	}

	rec := &OrderRecord{
		OrderID:        "ordA_" + randomHex(8),
		ClientOrderID:  clientOrderID,
		ScopeID:        scopeID,
		ProductID:      productID,
		StoreID:        storeID,
		ProtocolFamily: "ReceiptPull",
		ReceiptToken:   receiptToken,
		Status:         "PAID",
		EntitlementID:  item.EntitlementID,
		GrantItemID:    item.GrantItemID,
		GrantAmount:    item.GrantAmount,
		PriceUsd:       item.PriceUsd,
		Currency:       item.Currency,
		UpdatedAtMs:    time.Now().UnixMilli(),
	}

	tx, err := s.db.Begin()
	if err != nil {
		return nil, err
	}
	defer func() { _ = tx.Rollback() }()

	_, err = tx.Exec(
		`INSERT INTO iap_orders(order_id, client_order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, price_usd, currency, updated_at_ms)
		 VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`,
		rec.OrderID, rec.ClientOrderID, rec.ScopeID, rec.ProductID, rec.StoreID, rec.ProtocolFamily, rec.ReceiptToken,
		rec.Status, rec.EntitlementID, rec.GrantItemID, rec.GrantAmount, rec.PriceUsd, rec.Currency, rec.UpdatedAtMs,
	)
	if err != nil {
		return nil, err
	}
	if rec.EntitlementID != "" {
		if _, err := tx.Exec(`INSERT OR IGNORE INTO entitlements(scope_id, entitlement_id) VALUES (?, ?)`, scopeID, rec.EntitlementID); err != nil {
			return nil, err
		}
	}
	if rec.GrantItemID != "" && rec.GrantAmount > 0 {
		if err := adjustWalletTx(tx, scopeID, rec.GrantItemID, rec.GrantAmount); err != nil {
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
		PriceUsd:       item.PriceUsd,
		Currency:       item.Currency,
		UpdatedAtMs:    time.Now().UnixMilli(),
	}
	_, err := s.db.Exec(
		`INSERT INTO iap_orders(order_id, client_order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, price_usd, currency, updated_at_ms)
		 VALUES (?, '', ?, ?, ?, ?, '', ?, ?, ?, ?, ?, ?, ?)`,
		rec.OrderID, rec.ScopeID, rec.ProductID, rec.StoreID, rec.ProtocolFamily,
		rec.Status, rec.EntitlementID, rec.GrantItemID, rec.GrantAmount, rec.PriceUsd, rec.Currency, rec.UpdatedAtMs,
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
		`SELECT order_id, client_order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, price_usd, currency, updated_at_ms
		 FROM iap_orders WHERE order_id = ?`,
		orderID,
	).Scan(&rec.OrderID, &rec.ClientOrderID, &rec.ScopeID, &rec.ProductID, &rec.StoreID, &rec.ProtocolFamily,
		&rec.ReceiptToken, &rec.Status, &rec.EntitlementID, &rec.GrantItemID, &rec.GrantAmount,
		&rec.PriceUsd, &rec.Currency, &rec.UpdatedAtMs)
	if err != nil {
		if err == sql.ErrNoRows {
			return nil, ErrNotFound
		}
		return nil, err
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
		if rec.GrantItemID != "" && rec.GrantAmount > 0 {
			if err := adjustWalletTx(tx, rec.ScopeID, rec.GrantItemID, rec.GrantAmount); err != nil {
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
		`SELECT order_id, client_order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, price_usd, currency, updated_at_ms
		 FROM iap_orders WHERE order_id = ?`,
		orderID,
	).Scan(&rec.OrderID, &rec.ClientOrderID, &rec.ScopeID, &rec.ProductID, &rec.StoreID, &rec.ProtocolFamily,
		&rec.ReceiptToken, &rec.Status, &rec.EntitlementID, &rec.GrantItemID, &rec.GrantAmount,
		&rec.PriceUsd, &rec.Currency, &rec.UpdatedAtMs)
	if err != nil {
		return nil, false
	}
	return &rec, true
}

func (s *SQLiteStore) ProcessRefund(scopeID, orderID, revocationID string) (bool, error) {
	if orderID == "" || revocationID == "" {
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

	var status, targetScope, entID, grantItem string
	var grantAmt int64
	if scopeID != "" {
		err = tx.QueryRow(`SELECT status, scope_id, entitlement_id, grant_item_id, grant_amount FROM iap_orders WHERE order_id = ? AND scope_id = ?`, orderID, scopeID).
			Scan(&status, &targetScope, &entID, &grantItem, &grantAmt)
	} else {
		err = tx.QueryRow(`SELECT status, scope_id, entitlement_id, grant_item_id, grant_amount FROM iap_orders WHERE order_id = ?`, orderID).
			Scan(&status, &targetScope, &entID, &grantItem, &grantAmt)
	}
	if err != nil {
		if err == sql.ErrNoRows {
			return false, ErrNotFound
		}
		return false, err
	}

	now := time.Now().UnixMilli()
	// Already refunded or cancelled -> never double-clawback even with a brand-new revocationId!
	if status == "REFUNDED" || status == "CANCELLED" {
		if _, err := tx.Exec(`INSERT INTO revocations(revocation_id, scope_id, order_id, created_at_ms) VALUES (?, ?, ?, ?)`,
			revocationID, targetScope, orderID, now); err != nil {
			return false, err
		}
		return false, tx.Commit()
	}

	// Unpaid PENDING order -> cancel without revoking or clawing back grants that were never issued!
	if status == "PENDING" {
		if _, err := tx.Exec(`UPDATE iap_orders SET status = 'CANCELLED', updated_at_ms = ? WHERE order_id = ?`, now, orderID); err != nil {
			return false, err
		}
		if _, err := tx.Exec(`INSERT INTO revocations(revocation_id, scope_id, order_id, created_at_ms) VALUES (?, ?, ?, ?)`,
			revocationID, targetScope, orderID, now); err != nil {
			return false, err
		}
		return false, tx.Commit()
	}

	if _, err := tx.Exec(`UPDATE iap_orders SET status = 'REFUNDED', updated_at_ms = ? WHERE order_id = ?`, now, orderID); err != nil {
		return false, err
	}
	if entID != "" {
		if _, err := tx.Exec(`DELETE FROM entitlements WHERE scope_id = ? AND entitlement_id = ?`, targetScope, entID); err != nil {
			return false, err
		}
	}
	if grantItem != "" && grantAmt > 0 {
		if err := adjustWalletTx(tx, targetScope, grantItem, -grantAmt); err != nil {
			return false, err
		}
	}
	if _, err := tx.Exec(`INSERT INTO revocations(revocation_id, scope_id, order_id, created_at_ms) VALUES (?, ?, ?, ?)`,
		revocationID, targetScope, orderID, now); err != nil {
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

func (s *SQLiteStore) GetWalletBalance(scopeID, itemID string) int64 {
	s.mu.Lock()
	defer s.mu.Unlock()
	var bal int64
	if err := s.db.QueryRow(`SELECT balance FROM wallets WHERE scope_id = ? AND item_id = ?`, scopeID, itemID).Scan(&bal); err != nil {
		return 0
	}
	return bal
}

func adjustWalletTx(tx *sql.Tx, scopeID, itemID string, delta int64) error {
	var cur int64
	err := tx.QueryRow(`SELECT balance FROM wallets WHERE scope_id = ? AND item_id = ?`, scopeID, itemID).Scan(&cur)
	if err != nil && err != sql.ErrNoRows {
		return err
	}
	next := cur + delta
	if next < 0 {
		next = 0
	}
	_, err = tx.Exec(
		`INSERT INTO wallets(scope_id, item_id, balance) VALUES (?, ?, ?)
		 ON CONFLICT(scope_id, item_id) DO UPDATE SET balance = excluded.balance`,
		scopeID, itemID, next,
	)
	return err
}
