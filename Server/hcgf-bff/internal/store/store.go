package store

import (
	"crypto/rand"
	"encoding/hex"
	"errors"
	"strings"
	"sync"
	"time"
)

var (
	ErrNotFound          = errors.New("not_found")
	ErrVersionConflict   = errors.New("version_conflict")
	ErrCrossPlatform     = errors.New("cross_platform_migration_forbidden")
	ErrInvalidArgument   = errors.New("invalid_argument")
	ErrDuplicateReceipt  = errors.New("duplicate_receipt")
)

type CloudSaveRecord struct {
	ScopeID       string `json:"scopeId"`
	Version       int64  `json:"version"`
	PayloadBase64 string `json:"payloadBase64"`
	UpdatedAtMs   int64  `json:"updatedAtMs"`
}

type OrderRecord struct {
	OrderID        string `json:"orderId"`
	ScopeID        string `json:"scopeId"`
	ProductID      string `json:"productId"`
	StoreID        string `json:"storeId"`
	ProtocolFamily string `json:"protocolFamily"`
	ReceiptToken   string `json:"receiptToken,omitempty"`
	Status         string `json:"status"` // PENDING | PAID | REFUNDED
	EntitlementID  string `json:"entitlementId,omitempty"`
	GrantItemID    string `json:"grantItemId,omitempty"`
	GrantAmount    int64  `json:"grantAmount,omitempty"`
	UpdatedAtMs    int64  `json:"updatedAtMs"`
}

type ProductCatalogItem struct {
	ProductID     string
	EntitlementID string
	GrantItemID   string
	GrantAmount   int64
}

// Repository is the persistence boundary implemented by MemoryStore and SQLiteStore.
type Repository interface {
	IssueSession(scopeID string) (string, error)
	ResolveSession(token string) (string, bool)
	GetSave(scopeID string) (CloudSaveRecord, bool)
	PutSaveCAS(scopeID string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error)
	MigrateGuest(fromScope, toScope, migrationID string) error
	VerifyReceiptFamilyA(scopeID, storeID, productID, receiptToken string) (*OrderRecord, error)
	PrecreateOrderFamilyB(scopeID, storeID, productID string) (*OrderRecord, error)
	ConfirmOrderPushFamilyB(orderID string) (*OrderRecord, error)
	GetOrder(orderID string) (*OrderRecord, bool)
	ProcessRefund(scopeID, orderID, revocationID string) (bool, error)
	HasEntitlement(scopeID, entitlementID string) bool
	Close() error
}

func defaultCatalog() map[string]ProductCatalogItem {
	return map[string]ProductCatalogItem{
		"no_ads_pack":  {ProductID: "no_ads_pack", EntitlementID: "no_ads", GrantItemID: "gems", GrantAmount: 100},
		"starter_pack": {ProductID: "starter_pack", EntitlementID: "starter_pack", GrantItemID: "coins", GrantAmount: 2000},
		"gems_500":     {ProductID: "gems_500", GrantItemID: "gems", GrantAmount: 500},
	}
}

// Store is an in-memory Repository implementation for zero-setup local tests.
type Store struct {
	mu           sync.Mutex
	sessions     map[string]string          // token -> scopeId
	saves        map[string]CloudSaveRecord // scopeId -> save
	migrations   map[string]bool            // migrationId -> done
	orders       map[string]*OrderRecord    // orderId -> order
	receiptIndex map[string]string          // storeId|receipt -> orderId
	entitlements map[string]map[string]bool // scopeId -> set(entitlementId)
	revocations  map[string]bool            // revocationId -> done
	catalog      map[string]ProductCatalogItem
}

func NewMemoryStore() *Store {
	return &Store{
		sessions:     make(map[string]string),
		saves:        make(map[string]CloudSaveRecord),
		migrations:   make(map[string]bool),
		orders:       make(map[string]*OrderRecord),
		receiptIndex: make(map[string]string),
		entitlements: make(map[string]map[string]bool),
		revocations:  make(map[string]bool),
		catalog:      defaultCatalog(),
	}
}

func (s *Store) Close() error { return nil }

func (s *Store) IssueSession(scopeID string) (string, error) {
	scopeID = strings.TrimSpace(scopeID)
	if scopeID == "" {
		return "", ErrInvalidArgument
	}
	buf := make([]byte, 16)
	_, _ = rand.Read(buf)
	tok := "hcgf_" + hex.EncodeToString(buf)
	s.mu.Lock()
	defer s.mu.Unlock()
	s.sessions[tok] = scopeID
	return tok, nil
}

func (s *Store) ResolveSession(token string) (string, bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	scope, ok := s.sessions[token]
	return scope, ok
}

func (s *Store) GetSave(scopeID string) (CloudSaveRecord, bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	rec, ok := s.saves[scopeID]
	return rec, ok
}

func (s *Store) PutSaveCAS(scopeID string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	cur := s.saves[scopeID]
	if cur.Version != expectedVersion {
		return cur, ErrVersionConflict
	}
	next := CloudSaveRecord{
		ScopeID:       scopeID,
		Version:       cur.Version + 1,
		PayloadBase64: payloadBase64,
		UpdatedAtMs:   time.Now().UnixMilli(),
	}
	s.saves[scopeID] = next
	return next, nil
}

func (s *Store) MigrateGuest(fromScope, toScope, migrationID string) error {
	if fromScope == "" || toScope == "" || migrationID == "" {
		return ErrInvalidArgument
	}
	if platformOf(fromScope) != platformOf(toScope) {
		return ErrCrossPlatform
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.migrations[migrationID] {
		return nil // idempotent replay
	}
	if srcSave, ok := s.saves[fromScope]; ok {
		if _, dstExists := s.saves[toScope]; !dstExists {
			srcSave.ScopeID = toScope
			srcSave.Version = 1
			s.saves[toScope] = srcSave
		}
	}
	if srcEnts, ok := s.entitlements[fromScope]; ok {
		if s.entitlements[toScope] == nil {
			s.entitlements[toScope] = make(map[string]bool)
		}
		for e := range srcEnts {
			s.entitlements[toScope][e] = true
		}
	}
	s.migrations[migrationID] = true
	return nil
}

func (s *Store) VerifyReceiptFamilyA(scopeID, storeID, productID, receiptToken string) (*OrderRecord, error) {
	if scopeID == "" || storeID == "" || productID == "" || receiptToken == "" {
		return nil, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()

	key := storeID + "|" + receiptToken
	if existingID, ok := s.receiptIndex[key]; ok {
		return s.orders[existingID], nil // idempotent replay
	}
	item, ok := s.catalog[productID]
	if !ok {
		return nil, ErrNotFound
	}
	oid := "ordA_" + randomHex(8)
	rec := &OrderRecord{
		OrderID:        oid,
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
	s.orders[oid] = rec
	s.receiptIndex[key] = oid
	if item.EntitlementID != "" {
		s.grantEntitlementLocked(scopeID, item.EntitlementID)
	}
	return rec, nil
}

func (s *Store) PrecreateOrderFamilyB(scopeID, storeID, productID string) (*OrderRecord, error) {
	if scopeID == "" || storeID == "" || productID == "" {
		return nil, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	item, ok := s.catalog[productID]
	if !ok {
		return nil, ErrNotFound
	}
	oid := "ordB_" + randomHex(8)
	rec := &OrderRecord{
		OrderID:        oid,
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
	s.orders[oid] = rec
	return rec, nil
}

func (s *Store) ConfirmOrderPushFamilyB(orderID string) (*OrderRecord, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	rec, ok := s.orders[orderID]
	if !ok {
		return nil, ErrNotFound
	}
	if rec.Status == "PENDING" {
		rec.Status = "PAID"
		rec.UpdatedAtMs = time.Now().UnixMilli()
		if rec.EntitlementID != "" {
			s.grantEntitlementLocked(rec.ScopeID, rec.EntitlementID)
		}
	}
	return rec, nil
}

func (s *Store) GetOrder(orderID string) (*OrderRecord, bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	rec, ok := s.orders[orderID]
	return rec, ok
}

func (s *Store) ProcessRefund(scopeID, orderID, revocationID string) (bool, error) {
	if scopeID == "" || orderID == "" || revocationID == "" {
		return false, ErrInvalidArgument
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.revocations[revocationID] {
		return false, nil // idempotent replay
	}
	rec, ok := s.orders[orderID]
	if !ok || rec.ScopeID != scopeID {
		return false, ErrNotFound
	}
	rec.Status = "REFUNDED"
	rec.UpdatedAtMs = time.Now().UnixMilli()
	if rec.EntitlementID != "" && s.entitlements[scopeID] != nil {
		delete(s.entitlements[scopeID], rec.EntitlementID)
	}
	s.revocations[revocationID] = true
	return true, nil
}

func (s *Store) HasEntitlement(scopeID, entitlementID string) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.entitlements[scopeID] != nil && s.entitlements[scopeID][entitlementID]
}

func (s *Store) grantEntitlementLocked(scopeID, ent string) {
	if s.entitlements[scopeID] == nil {
		s.entitlements[scopeID] = make(map[string]bool)
	}
	s.entitlements[scopeID][ent] = true
}

func platformOf(scopeID string) string {
	// Format: appId|platformCode|playerId
	parts := strings.Split(scopeID, "|")
	if len(parts) >= 2 {
		return parts[1]
	}
	return ""
}

func randomHex(n int) string {
	b := make([]byte, n)
	_, _ = rand.Read(b)
	return hex.EncodeToString(b)
}
