package store

import (
	"context"
	"database/sql"
	"encoding/json"
	"errors"
	"io/fs"
	"math"
	"slices"
	"sort"
	"strconv"
	"strings"
	"sync"
	"time"

	"github.com/hcgf/hcgf-bff/migrations"
	_ "modernc.org/sqlite"
)

// SQLiteStore provides crash-safe durable persistence for the standard HCGF BFF
// using pure-Go modernc.org/sqlite (zero CGO requirement).
type SQLiteStore struct {
	db                       *sql.DB
	mu                       sync.Mutex
	catalog                  map[string]ProductCatalogItem
	receiptVerifier          ReceiptVerifier
	rewardVerifier           AuthoritativeRewardVerifier
	allowInsecureDevReceipts bool
	development              *bool
}

// NewSQLiteStore is the low-level constructor for embedded stores and fixtures.
// The persistent BFF must bind its database to the configured authentication mode.
func NewSQLiteStore(dsn string) (*SQLiteStore, error) {
	return openSQLiteStore(dsn, nil)
}

// OpenBFFSQLite checks the file before any schema migration or request handling.
// SQLite application_id is part of the file, so renaming it cannot change its mode.
func OpenBFFSQLite(dsn string, development bool, adoptLegacy string) (*SQLiteStore, error) {
	mode, expected := "production", 0x48434750 // HCGP
	if development {
		mode, expected = "development", 0x48434744 // HCGD
	}
	s, err := openSQLiteStore(dsn, func(db *sql.DB) error {
		ctx := context.Background()
		conn, err := db.Conn(ctx)
		if err != nil {
			return err
		}
		defer conn.Close()
		// Use BEGIN IMMEDIATE instead of DEFERRED so SQLite acquires the write lock up front
		// and honors PRAGMA busy_timeout rather than immediately returning SQLITE_BUSY on upgrade.
		if _, err := conn.ExecContext(ctx, "BEGIN IMMEDIATE"); err != nil {
			return err
		}
		committed := false
		defer func() {
			if !committed {
				_, _ = conn.ExecContext(ctx, "ROLLBACK")
			}
		}()
		var current int
		if err := conn.QueryRowContext(ctx, "PRAGMA application_id").Scan(&current); err != nil {
			return err
		}
		if current == expected {
			return nil
		}
		if current != 0 {
			return errors.New("SQLite environment mismatch: use a separate database for " + mode)
		}
		var populated bool
		if err := conn.QueryRowContext(ctx, "SELECT EXISTS(SELECT 1 FROM sqlite_schema)").Scan(&populated); err != nil {
			return err
		}
		if populated {
			if adoptLegacy != mode {
				return errors.New("unmarked SQLite database: verify provenance and backup before setting HCGF_ADOPT_LEGACY_SQLITE=" + mode)
			}
			var recognized bool
			if err := conn.QueryRowContext(ctx, "SELECT EXISTS(SELECT 1 FROM schema_migrations WHERE version='0001_init.sql')").Scan(&recognized); err != nil || !recognized {
				return errors.New("cannot confirm legacy HCGF database schema")
			}
		}
		// A concurrent first open must commit this same transaction or fail closed.
		if _, err := conn.ExecContext(ctx, "PRAGMA application_id = "+strconv.Itoa(expected)); err != nil {
			return err
		}
		if _, err := conn.ExecContext(ctx, "COMMIT"); err != nil {
			return err
		}
		committed = true
		return nil
	})
	if err != nil {
		return nil, err
	}
	s.development = &development
	return s, nil
}

func openSQLiteStore(dsn string, beforeMigration func(*sql.DB) error) (*SQLiteStore, error) {
	if strings.TrimSpace(dsn) == "" {
		return nil, ErrInvalidArgument
	}
	db, err := sql.Open("sqlite", dsn)
	if err != nil {
		return nil, err
	}
	db.SetMaxOpenConns(1)
	// Configure busy_timeout BEFORE beforeMigration so concurrent startup/rolling restarts
	// wait out short SQLite write locks instead of failing immediately with SQLITE_BUSY.
	if _, err := db.Exec(`PRAGMA busy_timeout = 5000;`); err != nil {
		_ = db.Close()
		return nil, err
	}
	if beforeMigration != nil {
		if err := beforeMigration(db); err != nil {
			_ = db.Close()
			return nil, err
		}
	}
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

// SetRewardVerifier configures the production SSV callback for POST /v1/monetization/rewards/fulfill.
func (s *SQLiteStore) SetRewardVerifier(verifier AuthoritativeRewardVerifier) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.rewardVerifier = verifier
}

// BindRouterMode pins the environment before serving requests. Multiple routers
// share sessions and verifier policy, so they must agree with each other and
// with the persistent database. Opening a file alone never opts into dev receipts.
func (s *SQLiteStore) BindRouterMode(development bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.development != nil && *s.development != development {
		panic("BFF store and router environments differ")
	}
	s.development = &development
	s.allowInsecureDevReceipts = development
}

func (s *SQLiteStore) SetCatalog(items []ProductCatalogItem) error {
	if len(items) == 0 {
		return ErrInvalidArgument
	}
	next := make(map[string]ProductCatalogItem, len(items))
	for _, it := range items {
		id := strings.TrimSpace(it.ProductID)
		if id == "" {
			continue
		}
		it.ProductID = id
		if it.Kind == "" {
			it.Kind = "Consumable"
		}
		if it.Currency == "" {
			it.Currency = "USD"
		}
		if err := it.normalizeGrants(); err != nil {
			return err
		}
		next[id] = it
	}
	if len(next) == 0 {
		return ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	s.catalog = next
	return nil
}

func (s *SQLiteStore) ListClientCatalog() []ClientProductCatalogItem {
	s.mu.Lock()
	defer s.mu.Unlock()
	ids := make([]string, 0, len(s.catalog))
	for id := range s.catalog {
		ids = append(ids, id)
	}
	sort.Strings(ids)
	out := make([]ClientProductCatalogItem, 0, len(ids))
	for _, id := range ids {
		it := s.catalog[id]
		skus := make(map[string]string, len(it.StoreSkus))
		for k, v := range it.StoreSkus {
			skus[k] = v
		}
		kind := it.Kind
		if kind == "" {
			kind = "Consumable"
		}
		cur := it.Currency
		if cur == "" {
			cur = "USD"
		}
		out = append(out, ClientProductCatalogItem{
			ProductID:        it.ProductID,
			Kind:             kind,
			StoreSkus:        skus,
			FallbackPriceUsd: it.PriceUsd,
			Currency:         cur,
		})
	}
	return out
}

func initSQLiteSchema(db *sql.DB) error {
	pragmas := []string{
		`PRAGMA busy_timeout=5000;`,
		`PRAGMA journal_mode=WAL;`,
		`CREATE TABLE IF NOT EXISTS schema_migrations (
			version TEXT PRIMARY KEY,
			applied_at_ms INTEGER NOT NULL
		);`,
	}
	for _, stmt := range pragmas {
		if _, err := db.Exec(stmt); err != nil {
			return err
		}
	}

	entries, err := fs.Glob(migrations.Files, "*.sql")
	if err != nil {
		return err
	}
	sort.Strings(entries)

	for _, name := range entries {
		var alreadyApplied int
		if err := db.QueryRow(`SELECT COUNT(1) FROM schema_migrations WHERE version = ?`, name).Scan(&alreadyApplied); err != nil {
			return err
		}
		if alreadyApplied > 0 {
			continue
		}

		raw, err := fs.ReadFile(migrations.Files, name)
		if err != nil {
			return err
		}
		tx, err := db.Begin()
		if err != nil {
			return err
		}
		if _, err := tx.Exec(string(raw)); err != nil {
			_ = tx.Rollback()
			return err
		}
		if _, err := tx.Exec(`INSERT INTO schema_migrations(version, applied_at_ms) VALUES (?, ?)`, name, time.Now().UnixMilli()); err != nil {
			_ = tx.Rollback()
			return err
		}
		if err := tx.Commit(); err != nil {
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
	tx, err := s.db.Begin()
	if err != nil {
		return "", err
	}
	defer tx.Rollback()
	now := time.Now().UnixMilli()
	// Timed-out clients may never receive their token. Reclaim those rows even
	// if they are never presented, with bounded work per successful issuance.
	if _, err := tx.Exec(`DELETE FROM sessions WHERE rowid IN (
		SELECT rowid FROM sessions WHERE created_at_ms <= ? ORDER BY created_at_ms LIMIT 64
	)`, now-SessionTTLMs); err != nil {
		return "", err
	}
	if _, err := tx.Exec(`INSERT INTO sessions(token, scope_id, created_at_ms) VALUES (?, ?, ?)`, tok, scopeID, now); err != nil {
		return "", err
	}
	if err := tx.Commit(); err != nil {
		return "", err
	}
	return tok, nil
}

func (s *SQLiteStore) ResolveSession(token string) (string, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	var scope string
	var createdAt int64
	err := s.db.QueryRow(`SELECT scope_id, created_at_ms FROM sessions WHERE token = ?`, token).Scan(&scope, &createdAt)
	if errors.Is(err, sql.ErrNoRows) {
		return "", ErrNotFound
	}
	if err != nil {
		return "", err
	}
	if createdAt <= time.Now().UnixMilli()-SessionTTLMs {
		_, _ = s.db.Exec(`DELETE FROM sessions WHERE token = ?`, token)
		return "", ErrNotFound
	}
	return scope, nil
}

func normalizeBucket(bucket string) string {
	b := strings.TrimSpace(bucket)
	if b == "" {
		return "HotProgress"
	}
	return b
}

func (s *SQLiteStore) GetSave(scopeID string) (CloudSaveRecord, bool, error) {
	return s.GetSaveBucket(scopeID, "HotProgress")
}

func (s *SQLiteStore) GetSaveBucket(scopeID, bucket string) (CloudSaveRecord, bool, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	if err := requireActiveScope(s.db, scopeID); err != nil {
		return CloudSaveRecord{}, false, err
	}
	b := normalizeBucket(bucket)
	var rec CloudSaveRecord
	err := s.db.QueryRow(
		`SELECT scope_id, bucket, version, payload_base64, updated_at_ms FROM cloud_saves_v2 WHERE scope_id = ? AND bucket = ?`,
		scopeID, b,
	).Scan(&rec.ScopeID, &rec.Bucket, &rec.Version, &rec.PayloadBase64, &rec.UpdatedAtMs)
	if err == sql.ErrNoRows {
		return CloudSaveRecord{}, false, nil
	}
	if err != nil {
		return CloudSaveRecord{}, false, err
	}
	return rec, true, nil
}

func (s *SQLiteStore) PutSaveCAS(scopeID string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error) {
	return s.PutSaveBucketCAS(scopeID, "HotProgress", expectedVersion, payloadBase64)
}

// Check before invoking external verifiers and again inside each write transaction.
// A second connection can migrate the guest while verification is in flight.
func requireActiveScope(tx interface{ QueryRow(string, ...any) *sql.Row }, scope string) error {
	var retired bool
	if err := tx.QueryRow("SELECT EXISTS(SELECT 1 FROM migrated_guests WHERE from_scope = ?)", scope).Scan(&retired); err != nil {
		return err
	}
	if retired {
		return ErrGuestMigrated
	}
	return nil
}

func (s *SQLiteStore) PutSaveBucketCAS(scopeID, bucket string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	b := normalizeBucket(bucket)

	tx, err := s.db.Begin()
	if err != nil {
		return CloudSaveRecord{}, err
	}
	defer func() { _ = tx.Rollback() }()

	// Start with a conditional write. Reading first lets another process
	// commit before we acquire the WAL writer lock (SQLITE_BUSY_SNAPSHOT).
	next := CloudSaveRecord{ScopeID: scopeID, Bucket: b, Version: expectedVersion + 1,
		PayloadBase64: payloadBase64, UpdatedAtMs: time.Now().UnixMilli()}
	var result sql.Result
	if expectedVersion == 0 {
		result, err = tx.Exec(
			"INSERT INTO cloud_saves_v2(scope_id,bucket,version,payload_base64,updated_at_ms) VALUES (?,?,1,?,?) ON CONFLICT(scope_id,bucket) DO NOTHING",
			scopeID, b, payloadBase64, next.UpdatedAtMs)
	} else {
		result, err = tx.Exec(
			"UPDATE cloud_saves_v2 SET version=?, payload_base64=?, updated_at_ms=? WHERE scope_id=? AND bucket=? AND version=?",
			next.Version, payloadBase64, next.UpdatedAtMs, scopeID, b, expectedVersion)
	}
	if err != nil {
		return CloudSaveRecord{}, err
	}
	// A retired guest must roll back even a successful provisional insert.
	if err := requireActiveScope(tx, scopeID); err != nil {
		return CloudSaveRecord{}, err
	}
	changed, err := result.RowsAffected()
	if err != nil {
		return CloudSaveRecord{}, err
	}
	if changed == 0 {
		cur := CloudSaveRecord{ScopeID: scopeID, Bucket: b}
		err = tx.QueryRow("SELECT version, payload_base64, updated_at_ms FROM cloud_saves_v2 WHERE scope_id=? AND bucket=?", scopeID, b).
			Scan(&cur.Version, &cur.PayloadBase64, &cur.UpdatedAtMs)
		if err != nil && err != sql.ErrNoRows {
			return CloudSaveRecord{}, err
		}
		return cur, ErrVersionConflict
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

	// Reserve the ID before reading. A second process must wait for this writer
	// instead of upgrading a stale WAL snapshot. Any failed transfer rolls back
	// the reservation together with the player's data.
	now := time.Now().UnixMilli()
	res, err := tx.Exec(`INSERT INTO guest_migrations(migration_id, from_scope, to_scope, created_at_ms)
		VALUES (?, ?, ?, ?) ON CONFLICT(migration_id) DO NOTHING`, migrationID, fromScope, toScope, now)
	if err != nil {
		return err
	}
	inserted, err := res.RowsAffected()
	if err != nil {
		return err
	}
	if inserted == 0 {
		var previousFrom, previousTo string
		if err := tx.QueryRow(`SELECT from_scope, to_scope FROM guest_migrations WHERE migration_id = ?`, migrationID).
			Scan(&previousFrom, &previousTo); err != nil {
			return err
		}
		if previousFrom != fromScope || previousTo != toScope {
			return ErrOperationConflict
		}
		return nil
	}

	if err := requireActiveScope(tx, toScope); err != nil {
		return err
	}
	var prevDst string
	err = tx.QueryRow(`SELECT to_scope FROM migrated_guests WHERE from_scope = ?`, fromScope).Scan(&prevDst)
	if err == nil {
		if prevDst != toScope {
			return ErrGuestMigrated
		}
		return tx.Commit()
	} else if err != sql.ErrNoRows {
		return err
	}

	// A receipt's client ID and a push order's server ID both identify local
	// grants and reversals. Never merge two orders onto the same key. A
	// precreate retry key has its own namespace and unique per-owner index.
	var conflict bool
	if err := tx.QueryRow(`WITH orders AS (
		SELECT scope_id, order_id, client_order_id, idempotency_key
		FROM iap_orders WHERE scope_id IN (?, ?)
	), keys AS (
		SELECT scope_id, 'order' AS kind, order_id AS token FROM orders
		UNION ALL SELECT scope_id, 'order', client_order_id FROM orders WHERE client_order_id != ''
		UNION ALL SELECT scope_id, 'precreate', idempotency_key FROM orders WHERE idempotency_key != ''
	)
	SELECT EXISTS(SELECT 1 FROM keys GROUP BY kind, token HAVING COUNT(DISTINCT scope_id) > 1)`,
		fromScope, toScope).Scan(&conflict); err != nil {
		return err
	}
	if conflict {
		return ErrOperationConflict
	}

	if _, err := tx.Exec(
		`INSERT OR IGNORE INTO cloud_saves_v2(scope_id, bucket, version, payload_base64, updated_at_ms)
		 SELECT ?, bucket, 1, payload_base64, updated_at_ms FROM cloud_saves_v2 WHERE scope_id = ?`,
		toScope, fromScope,
	); err != nil {
		return err
	}
	if _, err := tx.Exec(`DELETE FROM cloud_saves_v2 WHERE scope_id = ?`, fromScope); err != nil {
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

	// SQLite promotes overflowing INTEGER sums to REAL. Reject before the merge.
	var overflow bool
	if err := tx.QueryRow(`SELECT EXISTS(SELECT 1 FROM wallets src JOIN wallets dst ON src.item_id=dst.item_id
		WHERE src.scope_id=? AND dst.scope_id=? AND src.balance > ? - dst.balance)`, fromScope, toScope, math.MaxInt64).Scan(&overflow); err != nil {
		return err
	}
	if overflow {
		return ErrWalletOverflow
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
	if _, err := tx.Exec(`UPDATE revocations SET scope_id = ? WHERE scope_id = ?`, toScope, fromScope); err != nil {
		return err
	}
	if _, err := tx.Exec(`UPDATE authoritative_rewards SET scope_id = ? WHERE scope_id = ?`, toScope, fromScope); err != nil {
		return err
	}

	if _, err := tx.Exec(
		`INSERT INTO migrated_guests(from_scope, to_scope, migrated_at_ms) VALUES (?, ?, ?)`,
		fromScope, toScope, now,
	); err != nil {
		return err
	}
	return tx.Commit()
}

func marshalGrants(grants []RewardGrant) string {
	if len(grants) == 0 {
		return ""
	}
	b, err := json.Marshal(grants)
	if err != nil {
		return ""
	}
	return string(b)
}

var errFrozenGrants = errors.New("invalid frozen order grants")

func decodeOrderGrants(raw, item string, amount int64, count sql.NullInt64) ([]RewardGrant, error) {
	if raw == "" {
		if !count.Valid && strings.TrimSpace(item) != "" && amount > 0 {
			return []RewardGrant{{ItemID: item, Amount: amount, Origin: "Paid", Authority: "Local"}}, nil
		}
		if count.Int64 == 0 && item == "" && amount == 0 {
			return nil, nil
		}
		return nil, errFrozenGrants
	}
	var grants []RewardGrant
	if json.Unmarshal([]byte(raw), &grants) != nil || len(grants) == 0 ||
		(count.Valid && count.Int64 != int64(len(grants))) ||
		grants[0].ItemID != item || grants[0].Amount != amount {
		return nil, errFrozenGrants
	}
	for _, g := range grants {
		if !validGrant(g) {
			return nil, errFrozenGrants
		}
	}
	return grants, nil
}

func scanOrderRow(row interface {
	Scan(dest ...any) error
}) (*OrderRecord, error) {
	var rec OrderRecord
	var consistent bool
	var grantsJSON string
	var count sql.NullInt64
	err := row.Scan(
		&rec.OrderID, &rec.ClientOrderID, &rec.ScopeID, &rec.ProductID, &rec.StoreID, &rec.ProtocolFamily,
		&rec.ReceiptToken, &rec.Status, &rec.EntitlementID, &rec.GrantItemID, &rec.GrantAmount,
		&grantsJSON, &count, &rec.PriceUsd, &rec.Currency, &rec.UpdatedAtMs, &consistent,
	)
	if err != nil {
		return nil, err
	}
	if !consistent {
		return nil, errRefundState
	}
	rec.Grants, err = decodeOrderGrants(grantsJSON, rec.GrantItemID, rec.GrantAmount, count)
	if err != nil {
		return nil, err
	}
	return &rec, nil
}

// Read the order and its reversal evidence in the same SQLite snapshot.
// A late push must not turn a previously cancelled order back into a paid one.
const orderStateConsistent = `CASE
	WHEN status IN ('PENDING','PAID') THEN NOT EXISTS (
		SELECT 1 FROM revocations r WHERE r.order_id=iap_orders.order_id)
	WHEN status IN ('CANCELLED','REFUNDED') THEN
		EXISTS (SELECT 1 FROM revocations r WHERE r.order_id=iap_orders.order_id)
		AND NOT EXISTS (SELECT 1 FROM revocations r WHERE r.order_id=iap_orders.order_id
			AND (r.scope_id<>iap_orders.scope_id OR (r.entitlement_id<>''
				AND (iap_orders.status='CANCELLED' OR r.entitlement_id<>iap_orders.entitlement_id))))
	ELSE 0 END`

const orderSelectColumns = `order_id, client_order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, grants_json, grant_count, price_usd, currency, updated_at_ms, ` + orderStateConsistent

// beginOrderWrite takes SQLite's writer lock before checking order state.
// A deferred read followed by a write can fail with SQLITE_BUSY_SNAPSHOT
// when another BFF process commits in between. The empty UPDATE starts a
// write transaction without changing any rows or locking read-only queries.
func (s *SQLiteStore) beginOrderWrite() (*sql.Tx, error) {
	tx, err := s.db.Begin()
	if err != nil {
		return nil, err
	}
	if _, err := tx.Exec("UPDATE iap_orders SET status = status WHERE 0"); err != nil {
		_ = tx.Rollback()
		return nil, err
	}
	return tx, nil
}

// Unity OperationId accepts at most 160 ASCII token characters. Never trim
// external IDs: different database keys must not collapse into one local claim.
func validOperationKey(value string, prefixLength int) bool {
	if len(value) == 0 || len(value) > 160-prefixLength {
		return false
	}
	for i := 0; i < len(value); i++ {
		c := value[i]
		if !(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.' || c == ':') {
			return false
		}
	}
	return true
}

func (s *SQLiteStore) VerifyReceiptFamilyA(scopeID, storeID, clientOrderID, productID, receiptToken string) (*OrderRecord, error) {
	// Optional for older clients. Reserve space for both "iap:" and "refund:".
	if scopeID == "" || storeID == "" || productID == "" || receiptToken == "" ||
		(clientOrderID != "" && !validOperationKey(clientOrderID, len("refund:"))) {
		return nil, ErrInvalidArgument
	}
	s.mu.Lock()
	if err := requireActiveScope(s.db, scopeID); err != nil {
		s.mu.Unlock()
		return nil, err
	}

	lookup := func(q interface{ QueryRow(string, ...any) *sql.Row }, providerTxID string) (*OrderRecord, error) {
		existing, err := scanOrderRow(q.QueryRow(
			`SELECT `+orderSelectColumns+` FROM iap_orders WHERE store_id = ? AND receipt_token = ?`,
			storeID, receiptToken,
		))
		if err == sql.ErrNoRows && providerTxID != "" {
			existing, err = scanOrderRow(q.QueryRow(
				`SELECT `+orderSelectColumns+` FROM iap_orders WHERE store_id = ? AND provider_transaction_id = ?`,
				storeID, providerTxID,
			))
		}
		if err == nil {
			if existing.ScopeID != scopeID {
				return nil, ErrDuplicateReceipt
			}
			if existing.ProductID != productID {
				return nil, ErrSkuMismatch
			}
			// A client order is also the local fulfillment key. Never rebind an
			// already verified receipt to a second key, even for the same owner.
			if existing.ClientOrderID != clientOrderID {
				return nil, ErrDuplicateReceipt
			}
			return existing, nil // idempotent retry of the original purchase
		}
		return nil, err
	}
	if existing, err := lookup(s.db, ""); err != sql.ErrNoRows {
		s.mu.Unlock()
		return existing, err
	}

	item, ok := s.catalog[productID]
	verifier := s.receiptVerifier
	allowDev := s.allowInsecureDevReceipts
	s.mu.Unlock()
	if !ok {
		return nil, ErrNotFound
	}

	paidAmount := item.PriceUsd
	currency := item.Currency
	if currency == "" {
		currency = "USD"
	}
	providerTxID := ""

	if verifier != nil {
		vRes, err := verifier(storeID, productID, receiptToken)
		if err != nil {
			return nil, ErrVerificationFailed
		}
		// Anti-SKU-substitution guard: verified store SKU must match the configured catalog SKU for this store!
		if strings.TrimSpace(vRes.VerifiedStoreSku) != "" {
			expectedSku := item.ExpectedStoreSku(storeID)
			if vRes.VerifiedStoreSku != expectedSku && vRes.VerifiedStoreSku != item.ProductID {
				return nil, ErrSkuMismatch
			}
		}
		if vRes.PaidAmount > 0 {
			paidAmount = vRes.PaidAmount
		}
		if strings.TrimSpace(vRes.Currency) != "" {
			currency = strings.TrimSpace(vRes.Currency)
		}
		providerTxID = strings.TrimSpace(vRes.ProviderTransactionID)
	} else if !allowDev {
		// Fail CLOSED in production when no Apple/Google ReceiptVerifier is wired!
		return nil, ErrVerifierNotConfigured
	}

	grants := slices.Clone(item.Grants)
	primaryItem := item.GrantItemID
	primaryAmt := item.GrantAmount
	if len(grants) > 0 {
		primaryItem = grants[0].ItemID
		primaryAmt = grants[0].Amount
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
		GrantItemID:    primaryItem,
		GrantAmount:    primaryAmt,
		Grants:         grants,
		PriceUsd:       paidAmount,
		Currency:       currency,
		UpdatedAtMs:    time.Now().UnixMilli(),
	}

	s.mu.Lock()
	defer s.mu.Unlock()
	tx, err := s.beginOrderWrite()
	if err != nil {
		return nil, err
	}
	defer func() { _ = tx.Rollback() }()
	if err := requireActiveScope(tx, scopeID); err != nil {
		return nil, err
	}

	// Verification runs outside the lock and write transaction. A peer may have
	// accepted this receipt (or provider_transaction_id) while we were waiting for the store.
	if existing, err := lookup(tx, providerTxID); err != sql.ErrNoRows {
		return existing, err
	}

	// Locally issued purchases and their reversals share one key per owner across stores.
	if clientOrderID != "" {
		var taken bool
		if err := tx.QueryRow(`SELECT EXISTS(SELECT 1 FROM iap_orders WHERE scope_id = ? AND (client_order_id = ? OR order_id = ?))`,
			scopeID, clientOrderID, clientOrderID).Scan(&taken); err != nil {
			return nil, err
		}
		if taken {
			return nil, ErrOperationConflict
		}
	}

	_, err = tx.Exec(
		`INSERT INTO iap_orders(order_id, client_order_id, scope_id, product_id, store_id, protocol_family, receipt_token, provider_transaction_id, status, entitlement_id, grant_item_id, grant_amount, grants_json, grant_count, idempotency_key, price_usd, currency, updated_at_ms)
		 VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, '', ?, ?, ?)`,
		rec.OrderID, rec.ClientOrderID, rec.ScopeID, rec.ProductID, rec.StoreID, rec.ProtocolFamily, rec.ReceiptToken, providerTxID,
		rec.Status, rec.EntitlementID, rec.GrantItemID, rec.GrantAmount, marshalGrants(grants), len(grants), rec.PriceUsd, rec.Currency, rec.UpdatedAtMs,
	)
	if err != nil {
		return nil, err
	}
	if rec.EntitlementID != "" {
		if _, err := tx.Exec(`INSERT OR IGNORE INTO entitlements(scope_id, entitlement_id) VALUES (?, ?)`, scopeID, rec.EntitlementID); err != nil {
			return nil, err
		}
	}
	for _, g := range grants {
		if g.ItemID != "" && g.Amount > 0 {
			if err := adjustWalletTx(tx, scopeID, g.ItemID, g.Amount); err != nil {
				return nil, err
			}
		}
	}
	if err := tx.Commit(); err != nil {
		return nil, err
	}
	return rec, nil
}

func (s *SQLiteStore) PrecreateOrderFamilyB(scopeID, storeID, productID, idempotencyKey string) (*OrderRecord, error) {
	if scopeID == "" || storeID == "" || productID == "" {
		return nil, ErrInvalidArgument
	}
	idempotencyKey = strings.TrimSpace(idempotencyKey)
	s.mu.Lock()
	defer s.mu.Unlock()

	// Keep eligibility and reservation in the same SQLite snapshot. A concurrent
	// writer on another connection must never commit against a stale read.
	tx, err := s.beginOrderWrite()
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	if err := requireActiveScope(tx, scopeID); err != nil {
		return nil, err
	}

	// Idempotent precreate retry protection via optional Idempotency-Key header
	if idempotencyKey != "" {
		existing, err := scanOrderRow(tx.QueryRow(
			`SELECT `+orderSelectColumns+` FROM iap_orders WHERE scope_id = ? AND idempotency_key = ?`,
			scopeID, idempotencyKey,
		))
		if err == nil {
			if existing.StoreID != storeID || existing.ProductID != productID {
				return nil, ErrSkuMismatch
			}
			return existing, nil
		} else if err != sql.ErrNoRows {
			return nil, err
		}
	}

	item, ok := s.catalog[productID]
	if !ok {
		return nil, ErrNotFound
	}

	// A pending checkout on another device or store also reserves this right.
	// Only authoritative cancellation or settlement can release it.
	if strings.EqualFold(item.Kind, "NonConsumable") && strings.TrimSpace(item.EntitlementID) != "" {
		var owned int
		if err := tx.QueryRow(`SELECT COUNT(1) FROM entitlements WHERE scope_id = ? AND entitlement_id = ?`, scopeID, item.EntitlementID).Scan(&owned); err != nil {
			return nil, err
		}
		if owned > 0 {
			return nil, ErrAlreadyOwned
		}
		var pending int
		if err := tx.QueryRow(`SELECT EXISTS(SELECT 1 FROM iap_orders
			WHERE scope_id = ? AND entitlement_id = ? AND status = 'PENDING')`,
			scopeID, item.EntitlementID).Scan(&pending); err != nil {
			return nil, err
		}
		if pending != 0 {
			return nil, ErrOrderPending
		}
	}

	grants := slices.Clone(item.Grants)
	primaryItem := item.GrantItemID
	primaryAmt := item.GrantAmount
	if len(grants) > 0 {
		primaryItem = grants[0].ItemID
		primaryAmt = grants[0].Amount
	}
	currency := item.Currency
	if currency == "" {
		currency = "USD"
	}

	rec := &OrderRecord{
		OrderID:        "ordB_" + randomHex(8),
		ScopeID:        scopeID,
		ProductID:      productID,
		StoreID:        storeID,
		ProtocolFamily: "OrderPrecreatePushPoll",
		Status:         "PENDING",
		EntitlementID:  item.EntitlementID,
		GrantItemID:    primaryItem,
		GrantAmount:    primaryAmt,
		Grants:         grants,
		PriceUsd:       item.PriceUsd,
		Currency:       currency,
		UpdatedAtMs:    time.Now().UnixMilli(),
	}
	_, err = tx.Exec(
		`INSERT INTO iap_orders(order_id, client_order_id, scope_id, product_id, store_id, protocol_family, receipt_token, status, entitlement_id, grant_item_id, grant_amount, grants_json, grant_count, idempotency_key, price_usd, currency, updated_at_ms)
		 VALUES (?, '', ?, ?, ?, ?, '', ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`,
		rec.OrderID, rec.ScopeID, rec.ProductID, rec.StoreID, rec.ProtocolFamily,
		rec.Status, rec.EntitlementID, rec.GrantItemID, rec.GrantAmount, marshalGrants(grants), len(grants), idempotencyKey, rec.PriceUsd, rec.Currency, rec.UpdatedAtMs,
	)
	if err != nil {
		return nil, err
	}
	if err := tx.Commit(); err != nil {
		return nil, err
	}
	return rec, nil
}

func (s *SQLiteStore) ConfirmOrderPushFamilyB(orderID string) (*OrderRecord, error) {
	s.mu.Lock()
	defer s.mu.Unlock()

	tx, err := s.beginOrderWrite()
	if err != nil {
		return nil, err
	}
	defer func() { _ = tx.Rollback() }()

	rec, err := scanOrderRow(tx.QueryRow(`SELECT `+orderSelectColumns+` FROM iap_orders WHERE order_id = ?`, orderID))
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
		for _, g := range rec.Grants {
			if g.ItemID != "" && g.Amount > 0 {
				if err := adjustWalletTx(tx, rec.ScopeID, g.ItemID, g.Amount); err != nil {
					return nil, err
				}
			}
		}
	}
	if err := tx.Commit(); err != nil {
		return nil, err
	}
	return rec, nil
}

func (s *SQLiteStore) GetOrderByIdempotencyKey(scopeID, idempotencyKey string) (*OrderRecord, error) {
	scopeID = strings.TrimSpace(scopeID)
	idempotencyKey = strings.TrimSpace(idempotencyKey)
	if scopeID == "" || idempotencyKey == "" {
		return nil, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	tx, err := s.db.Begin()
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	if err := requireActiveScope(tx, scopeID); err != nil {
		return nil, err
	}
	rec, err := scanOrderRow(tx.QueryRow("SELECT "+orderSelectColumns+" FROM iap_orders WHERE scope_id = ? AND idempotency_key = ?", scopeID, idempotencyKey))
	if err == sql.ErrNoRows {
		return nil, ErrNotFound
	}
	return rec, err
}

func (s *SQLiteStore) GetOrder(scopeID, orderID string) (*OrderRecord, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	tx, err := s.db.Begin()
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	if err := requireActiveScope(tx, scopeID); err != nil {
		return nil, err
	}
	rec, err := scanOrderRow(tx.QueryRow("SELECT "+orderSelectColumns+" FROM iap_orders WHERE order_id = ? AND scope_id = ?", orderID, scopeID))
	if err == sql.ErrNoRows {
		return nil, ErrNotFound
	}
	return rec, err
}

var errRefundState = errors.New("inconsistent refund and order")

func validRevocation(status, orderEntitlement, revokedEntitlement string) bool {
	switch status {
	case "CANCELLED":
		return revokedEntitlement == ""
	case "REFUNDED":
		return revokedEntitlement == "" || revokedEntitlement == orderEntitlement
	default:
		return false
	}
}

func (s *SQLiteStore) ProcessRefund(scopeID, orderID, revocationID string) (bool, error) {
	if orderID == "" || !validOperationKey(revocationID, 0) {
		return false, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()

	tx, err := s.beginOrderWrite()
	if err != nil {
		return false, err
	}
	defer func() { _ = tx.Rollback() }()

	var priorScope, priorOrder, priorEntitlement, priorStatus, orderEntitlement string
	err = tx.QueryRow(`SELECT r.scope_id,r.order_id,r.entitlement_id,COALESCE(o.status,''),COALESCE(o.entitlement_id,'')
		FROM revocations r LEFT JOIN iap_orders o ON r.order_id=o.order_id AND r.scope_id=o.scope_id
		WHERE r.revocation_id = ?`, revocationID).Scan(&priorScope, &priorOrder, &priorEntitlement, &priorStatus, &orderEntitlement)
	if err == nil {
		if priorOrder != orderID || (scopeID != "" && priorScope != scopeID) {
			return false, ErrOperationConflict
		}
		if !validRevocation(priorStatus, orderEntitlement, priorEntitlement) {
			return false, errRefundState
		}
		return false, nil
	}
	if err != sql.ErrNoRows {
		return false, err
	}

	var status, targetScope, entID, grantItem, grantsJSON string
	var grantAmt int64
	var count sql.NullInt64
	if scopeID != "" {
		err = tx.QueryRow(`SELECT status, scope_id, entitlement_id, grant_item_id, grant_amount, grants_json, grant_count FROM iap_orders WHERE order_id = ? AND scope_id = ?`, orderID, scopeID).
			Scan(&status, &targetScope, &entID, &grantItem, &grantAmt, &grantsJSON, &count)
	} else {
		err = tx.QueryRow(`SELECT status, scope_id, entitlement_id, grant_item_id, grant_amount, grants_json, grant_count FROM iap_orders WHERE order_id = ?`, orderID).
			Scan(&status, &targetScope, &entID, &grantItem, &grantAmt, &grantsJSON, &count)
	}
	if err != nil {
		if err == sql.ErrNoRows {
			return false, ErrNotFound
		}
		return false, err
	}

	now := time.Now().UnixMilli()
	var owner, revoked string
	err = tx.QueryRow(`SELECT scope_id, entitlement_id FROM revocations WHERE order_id=? ORDER BY rowid LIMIT 1`, orderID).Scan(&owner, &revoked)
	if err != nil && err != sql.ErrNoRows {
		return false, err
	}
	// Already refunded or cancelled -> never double-clawback even with a brand-new revocationId!
	if status == "REFUNDED" || status == "CANCELLED" {
		if err != nil || owner != targetScope || !validRevocation(status, entID, revoked) {
			return false, errRefundState
		}
		if _, err := tx.Exec(`INSERT INTO revocations(revocation_id, scope_id, order_id, entitlement_id, created_at_ms) VALUES (?, ?, ?, ?, ?)`,
			revocationID, targetScope, orderID, "", now); err != nil {
			return false, err
		}
		return false, tx.Commit()
	}

	// A second event ID must never debit an order whose state has regressed.
	if status != "PENDING" && status != "PAID" {
		return false, errRefundState
	}
	if err == nil {
		return false, errRefundState
	}

	// Unpaid PENDING order -> cancel without revoking or clawing back grants that were never issued!
	if status == "PENDING" {
		if _, err := tx.Exec(`UPDATE iap_orders SET status = 'CANCELLED', updated_at_ms = ? WHERE order_id = ?`, now, orderID); err != nil {
			return false, err
		}
		if _, err := tx.Exec(`INSERT INTO revocations(revocation_id, scope_id, order_id, entitlement_id, created_at_ms) VALUES (?, ?, ?, '', ?)`,
			revocationID, targetScope, orderID, now); err != nil {
			return false, err
		}
		return false, tx.Commit()
	}

	if _, err := tx.Exec(`UPDATE iap_orders SET status = 'REFUNDED', updated_at_ms = ? WHERE order_id = ?`, now, orderID); err != nil {
		return false, err
	}
	revokedEnt := ""
	if entID != "" {
		// Only revoke entitlement if NO other active PAID order grants the same entitlementId!
		var otherPaid int
		if err := tx.QueryRow(
			`SELECT COUNT(1) FROM iap_orders WHERE scope_id = ? AND entitlement_id = ? AND status = 'PAID' AND order_id != ?`,
			targetScope, entID, orderID,
		).Scan(&otherPaid); err != nil {
			return false, err
		}
		if otherPaid == 0 {
			if _, err := tx.Exec(`DELETE FROM entitlements WHERE scope_id = ? AND entitlement_id = ?`, targetScope, entID); err != nil {
				return false, err
			}
			revokedEnt = entID
		}
	}

	grants, err := decodeOrderGrants(grantsJSON, grantItem, grantAmt, count)
	if err != nil {
		return false, err
	}
	for _, g := range grants {
		if g.ItemID != "" && g.Amount > 0 && !strings.EqualFold(g.Origin, "Free") {
			if err := adjustWalletTx(tx, targetScope, g.ItemID, -g.Amount); err != nil {
				return false, err
			}
		}
	}

	if _, err := tx.Exec(`INSERT INTO revocations(revocation_id, scope_id, order_id, entitlement_id, created_at_ms) VALUES (?, ?, ?, ?, ?)`,
		revocationID, targetScope, orderID, revokedEnt, now); err != nil {
		return false, err
	}
	if err := tx.Commit(); err != nil {
		return false, err
	}
	return true, nil
}

func readReward(q interface{ QueryRow(string, ...any) *sql.Row }, scopeID, operationID, source string, normalized []RewardGrant) (*AuthoritativeRewardRecord, error) {
	var existing AuthoritativeRewardRecord
	var existingGrantsJSON string
	err := q.QueryRow(
		`SELECT operation_id, scope_id, source, grants_json, created_at_ms FROM authoritative_rewards WHERE operation_id = ?`,
		operationID,
	).Scan(&existing.OperationID, &existing.ScopeID, &existing.Source, &existingGrantsJSON, &existing.CreatedAtMs)
	if err != nil {
		return nil, err
	}
	if existing.ScopeID != scopeID || existing.Source != source {
		return nil, ErrOperationConflict
	}
	if err := json.Unmarshal([]byte(existingGrantsJSON), &existing.Grants); err != nil {
		return nil, err
	}
	if !slices.Equal(existing.Grants, normalized) {
		return nil, ErrOperationConflict
	}
	return &existing, nil
}

func (s *SQLiteStore) FulfillAuthoritativeReward(scopeID, operationID, source, verificationProof string, grants []RewardGrant) (*AuthoritativeRewardRecord, bool, error) {
	scopeID = strings.TrimSpace(scopeID)
	operationID = strings.TrimSpace(operationID)
	source = strings.TrimSpace(source)
	// IAP authoritative items are settled only by the paid order transaction.
	if scopeID == "" || operationID == "" || len(grants) == 0 || strings.HasPrefix(operationID, "iap:") || strings.HasPrefix(source, "iap:") {
		return nil, false, ErrInvalidArgument
	}
	normalized := make([]RewardGrant, 0, len(grants))
	for _, g := range grants {
		itemID := strings.TrimSpace(g.ItemID)
		if itemID == "" || g.Amount <= 0 {
			return nil, false, ErrInvalidArgument
		}
		origin := strings.TrimSpace(g.Origin)
		if origin == "" {
			origin = "Free"
		} else if origin != "Free" && origin != "Paid" {
			return nil, false, ErrInvalidArgument
		}
		authority := strings.TrimSpace(g.Authority)
		if authority != "" && authority != "Authoritative" {
			return nil, false, ErrInvalidArgument
		}
		normalized = append(normalized, RewardGrant{
			ItemID:    itemID,
			Amount:    g.Amount,
			Origin:    origin,
			Authority: "Authoritative",
		})
	}

	s.mu.Lock()
	if err := requireActiveScope(s.db, scopeID); err != nil {
		s.mu.Unlock()
		return nil, false, err
	}

	if existing, err := readReward(s.db, scopeID, operationID, source, normalized); err != sql.ErrNoRows {
		s.mu.Unlock()
		return existing, false, err
	}
	verifier := s.rewardVerifier
	allowDev := s.allowInsecureDevReceipts
	s.mu.Unlock()

	if verifier != nil {
		if err := verifier(scopeID, operationID, source, verificationProof, normalized); err != nil {
			return nil, false, ErrVerificationFailed
		}
	} else if !allowDev {
		return nil, false, ErrVerifierNotConfigured
	}

	now := time.Now().UnixMilli()
	rec := &AuthoritativeRewardRecord{
		OperationID: operationID,
		ScopeID:     scopeID,
		Source:      source,
		Grants:      normalized,
		CreatedAtMs: now,
	}

	s.mu.Lock()
	defer s.mu.Unlock()
	tx, err := s.db.Begin()
	if err != nil {
		return nil, false, err
	}
	defer func() { _ = tx.Rollback() }()
	// Another process may have committed while the verifier was running.
	// Acquire the write lock before reading the guest state to avoid a stale
	// WAL snapshot. A retired guest rolls back the provisional insert.
	result, err := tx.Exec(
		`INSERT INTO authoritative_rewards(operation_id, scope_id, source, grants_json, created_at_ms) VALUES (?, ?, ?, ?, ?)
		ON CONFLICT(operation_id) DO NOTHING`,
		rec.OperationID, rec.ScopeID, rec.Source, marshalGrants(normalized), rec.CreatedAtMs,
	)
	if err != nil {
		return nil, false, err
	}
	if err := requireActiveScope(tx, scopeID); err != nil {
		return nil, false, err
	}
	inserted, err := result.RowsAffected()
	if err != nil {
		return nil, false, err
	}
	if inserted == 0 {
		existing, err := readReward(tx, scopeID, operationID, source, normalized)
		return existing, false, err
	}
	for _, g := range normalized {
		if err := adjustWalletTx(tx, scopeID, g.ItemID, g.Amount); err != nil {
			return nil, false, err
		}
	}
	if err := tx.Commit(); err != nil {
		return nil, false, err
	}
	return rec, true, nil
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

func (s *SQLiteStore) MonetizationState(scopeID string) ([]string, []RevocationRecord, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	tx, err := s.db.Begin()
	if err != nil {
		return nil, nil, err
	}
	defer tx.Rollback()
	if err := requireActiveScope(tx, scopeID); err != nil {
		return nil, nil, err
	}
	// An event-driven query alone cannot see a missing reversal.
	var inconsistent bool
	if err := tx.QueryRow(`SELECT EXISTS(SELECT 1 FROM iap_orders WHERE scope_id=? AND NOT (`+orderStateConsistent+`))`, scopeID).Scan(&inconsistent); err != nil {
		return nil, nil, err
	}
	if inconsistent {
		return nil, nil, errRefundState
	}
	rights, err := listEntitlements(tx, scopeID)
	if err != nil {
		return nil, nil, err
	}
	events, err := listRevocations(tx, scopeID)
	if err != nil {
		return nil, nil, err
	}
	return rights, events, tx.Commit()
}

func listEntitlements(tx *sql.Tx, scopeID string) ([]string, error) {
	rows, err := tx.Query(`SELECT entitlement_id FROM entitlements WHERE scope_id = ? ORDER BY entitlement_id ASC`, scopeID)
	if err != nil {
		return nil, err
	}
	defer func() { _ = rows.Close() }()
	res := make([]string, 0)
	for rows.Next() {
		var id string
		if err := rows.Scan(&id); err != nil {
			return nil, err
		}
		res = append(res, id)
	}
	return res, rows.Err()
}

func listRevocations(tx *sql.Tx, scopeID string) ([]RevocationRecord, error) {
	rows, err := tx.Query(
		// A provider may retry a refund with another event ID. Only the original
		// event records whether this was the last paid grant of the entitlement.
		`SELECT r.revocation_id, r.order_id, r.entitlement_id, r.created_at_ms, COALESCE(o.client_order_id, ''),
		        o.status, o.entitlement_id, o.grants_json, COALESCE(o.grant_item_id, ''), COALESCE(o.grant_amount, 0), o.grant_count
		 FROM revocations r LEFT JOIN iap_orders o ON r.order_id=o.order_id AND r.scope_id=o.scope_id
		 WHERE r.rowid IN (SELECT MIN(rowid) FROM revocations WHERE scope_id = ? GROUP BY order_id)
		 ORDER BY r.created_at_ms, r.rowid`,
		scopeID,
	)
	if err != nil {
		return nil, err
	}
	defer func() { _ = rows.Close() }()
	res := make([]RevocationRecord, 0)
	for rows.Next() {
		var r RevocationRecord
		var status, orderEntitlement, frozen, legacyItem string
		var legacyAmount int64
		var count sql.NullInt64
		if err := rows.Scan(&r.RevocationID, &r.OrderID, &r.EntitlementID, &r.CreatedAtMs, &r.ClientOrderID,
			&status, &orderEntitlement, &frozen, &legacyItem, &legacyAmount, &count); err != nil {
			return nil, err
		}
		if !validRevocation(status, orderEntitlement, r.EntitlementID) {
			return nil, errRefundState
		}
		r.OrderStatus = status
		// Only reverse paid grants that the original order could have delivered locally.
		// A cancelled push order never granted anything. Never consult the current catalog.
		if status == "REFUNDED" {
			grants, err := decodeOrderGrants(frozen, legacyItem, legacyAmount, count)
			if err != nil {
				return nil, err
			}
			for _, g := range grants {
				if strings.EqualFold(g.Origin, "Paid") && strings.EqualFold(g.Authority, "Local") {
					r.LocalPaid = append(r.LocalPaid, g)
				}
			}
		}
		res = append(res, r)
	}
	return res, rows.Err()
}

func (s *SQLiteStore) GetWalletBalance(scopeID, itemID string) (int64, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	if err := requireActiveScope(s.db, scopeID); err != nil {
		return 0, err
	}
	var bal int64
	if err := s.db.QueryRow(`SELECT balance FROM wallets WHERE scope_id = ? AND item_id = ?`, scopeID, itemID).Scan(&bal); err != nil {
		if err == sql.ErrNoRows {
			return 0, nil
		}
		return 0, err
	}
	return bal, nil
}

func adjustWalletTx(tx *sql.Tx, scopeID, itemID string, delta int64) error {
	var cur int64
	err := tx.QueryRow(`SELECT balance FROM wallets WHERE scope_id = ? AND item_id = ?`, scopeID, itemID).Scan(&cur)
	if err != nil && err != sql.ErrNoRows {
		return err
	}
	if delta > 0 && cur > math.MaxInt64-delta {
		return ErrWalletOverflow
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
