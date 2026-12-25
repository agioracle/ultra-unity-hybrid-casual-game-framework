package store

import (
	"crypto/rand"
	"encoding/hex"
	"errors"
	"strings"
)

const SessionTTLMs int64 = 24 * 60 * 60 * 1000 // 24 hours

var (
	ErrNotFound             = errors.New("not_found")
	ErrVersionConflict      = errors.New("version_conflict")
	ErrCrossPlatform        = errors.New("cross_platform_migration_forbidden")
	ErrInvalidArgument      = errors.New("invalid_argument")
	ErrDuplicateReceipt     = errors.New("duplicate_receipt")
	ErrGuestMigrated        = errors.New("guest_already_migrated")
	ErrVerificationFailed   = errors.New("receipt_verification_failed")
	ErrVerifierNotConfigured = errors.New("receipt_verifier_required")
)

type CloudSaveRecord struct {
	ScopeID       string `json:"scopeId"`
	Bucket        string `json:"bucket,omitempty"`
	Version       int64  `json:"version"`
	PayloadBase64 string `json:"payloadBase64"`
	UpdatedAtMs   int64  `json:"updatedAtMs"`
}

type OrderRecord struct {
	OrderID        string  `json:"orderId"`
	ClientOrderID  string  `json:"clientOrderId,omitempty"`
	ScopeID        string  `json:"scopeId"`
	ProductID      string  `json:"productId"`
	StoreID        string  `json:"storeId"`
	ProtocolFamily string  `json:"protocolFamily"`
	ReceiptToken   string  `json:"receiptToken,omitempty"`
	Status         string  `json:"status"` // PENDING | PAID | REFUNDED | CANCELLED
	EntitlementID  string  `json:"entitlementId,omitempty"`
	GrantItemID    string  `json:"grantItemId,omitempty"`
	GrantAmount    int64   `json:"grantAmount,omitempty"`
	PriceUsd       float64 `json:"priceUsd,omitempty"`
	Currency       string  `json:"currency,omitempty"`
	UpdatedAtMs    int64   `json:"updatedAtMs"`
}

type ProductCatalogItem struct {
	ProductID     string
	EntitlementID string
	GrantItemID   string
	GrantAmount   int64
	PriceUsd      float64
	Currency      string
}

// ReceiptVerifier validates a third-party store receipt (Apple App Store Server API / Google Play Developer API)
// before the BFF marks a Family A order as PAID.
type ReceiptVerifier func(storeID, productID, receiptToken string) error

// Repository is the single persistence boundary implemented by SQLiteStore (durable file or :memory:).
type Repository interface {
	IssueSession(scopeID string) (string, error)
	ResolveSession(token string) (string, bool)
	GetSave(scopeID string) (CloudSaveRecord, bool)
	GetSaveBucket(scopeID, bucket string) (CloudSaveRecord, bool)
	PutSaveCAS(scopeID string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error)
	PutSaveBucketCAS(scopeID, bucket string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error)
	MigrateGuest(fromScope, toScope, migrationID string) error
	VerifyReceiptFamilyA(scopeID, storeID, clientOrderID, productID, receiptToken string) (*OrderRecord, error)
	PrecreateOrderFamilyB(scopeID, storeID, productID string) (*OrderRecord, error)
	ConfirmOrderPushFamilyB(orderID string) (*OrderRecord, error)
	GetOrder(orderID string) (*OrderRecord, bool)
	ProcessRefund(scopeID, orderID, revocationID string) (bool, error)
	HasEntitlement(scopeID, entitlementID string) bool
	ListEntitlements(scopeID string) []string
	GetWalletBalance(scopeID, itemID string) int64
	SetAllowInsecureDevReceipts(allow bool)
	Close() error
}

func defaultCatalog() map[string]ProductCatalogItem {
	return map[string]ProductCatalogItem{
		"no_ads_pack":  {ProductID: "no_ads_pack", EntitlementID: "no_ads", GrantItemID: "gems", GrantAmount: 100, PriceUsd: 2.99, Currency: "USD"},
		"starter_pack": {ProductID: "starter_pack", EntitlementID: "starter_pack", GrantItemID: "coins", GrantAmount: 2000, PriceUsd: 1.99, Currency: "USD"},
		"gems_500":     {ProductID: "gems_500", GrantItemID: "gems", GrantAmount: 500, PriceUsd: 4.99, Currency: "USD"},
	}
}

// NewMemoryStore returns an in-memory SQLiteStore so dev/tests execute the exact same SQL transactions as production.
func NewMemoryStore() *SQLiteStore {
	st, err := NewSQLiteStore(":memory:")
	if err != nil {
		panic("failed to open in-memory sqlite store: " + err.Error())
	}
	return st
}

// gameAndPlatformOf extracts (appId, platformCode) from either C# PlatformScope.StorageId
// ("appId__platformCode__playerId") or pipe format ("appId|platformCode|playerId").
func gameAndPlatformOf(scopeID string) (string, string) {
	var parts []string
	if strings.Contains(scopeID, "__") {
		parts = strings.Split(scopeID, "__")
	} else {
		parts = strings.Split(scopeID, "|")
	}
	if len(parts) < 3 || parts[0] == "" || parts[1] == "" || parts[2] == "" {
		return "", ""
	}
	return parts[0], parts[1]
}

func randomHex(n int) string {
	b := make([]byte, n)
	if _, err := rand.Read(b); err != nil {
		panic("crypto/rand failure: " + err.Error())
	}
	return hex.EncodeToString(b)
}
