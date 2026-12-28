package store

import (
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"errors"
	"os"
	"strings"
)

const SessionTTLMs int64 = 24 * 60 * 60 * 1000 // 24 hours

var (
	ErrWalletOverflow        = errors.New("wallet_overflow")
	ErrNotFound              = errors.New("not_found")
	ErrVersionConflict       = errors.New("version_conflict")
	ErrCrossPlatform         = errors.New("cross_platform_migration_forbidden")
	ErrInvalidArgument       = errors.New("invalid_argument")
	ErrDuplicateReceipt      = errors.New("duplicate_receipt")
	ErrGuestMigrated         = errors.New("guest_already_migrated")
	ErrVerificationFailed    = errors.New("receipt_verification_failed")
	ErrVerifierNotConfigured = errors.New("receipt_verifier_required")
	ErrAlreadyOwned          = errors.New("already_owned")
	ErrOrderPending          = errors.New("order_pending")
	ErrSkuMismatch           = errors.New("store_sku_mismatch")
	ErrOperationConflict     = errors.New("operation_owner_conflict")
)

type CloudSaveRecord struct {
	ScopeID       string `json:"scopeId"`
	Bucket        string `json:"bucket,omitempty"`
	Version       int64  `json:"version"`
	PayloadBase64 string `json:"payloadBase64"`
	UpdatedAtMs   int64  `json:"updatedAtMs"`
}

// RewardGrant represents a single item reward inside a multi-item bundle or authoritative reward grant.
type RewardGrant struct {
	ItemID    string `json:"itemId"`
	Amount    int64  `json:"amount"`
	Origin    string `json:"origin,omitempty"`    // "Paid" | "Free"
	Authority string `json:"authority,omitempty"` // "Local" | "Authoritative"
}

type OrderRecord struct {
	OrderID        string        `json:"orderId"`
	ClientOrderID  string        `json:"clientOrderId,omitempty"`
	ScopeID        string        `json:"scopeId"`
	ProductID      string        `json:"productId"`
	StoreID        string        `json:"storeId"`
	ProtocolFamily string        `json:"protocolFamily"`
	ReceiptToken   string        `json:"-"`
	Status         string        `json:"status"` // PENDING | PAID | REFUNDED | CANCELLED
	EntitlementID  string        `json:"entitlementId,omitempty"`
	GrantItemID    string        `json:"grantItemId,omitempty"`
	GrantAmount    int64         `json:"grantAmount,omitempty"`
	Grants         []RewardGrant `json:"grants,omitempty"`
	PriceUsd       float64       `json:"priceUsd,omitempty"`
	Currency       string        `json:"currency,omitempty"`
	UpdatedAtMs    int64         `json:"updatedAtMs"`
}

type RevocationRecord struct {
	OrderStatus   string        `json:"orderStatus"`
	LocalPaid     []RewardGrant `json:"localPaid,omitempty"`
	ClientOrderID string        `json:"clientOrderId,omitempty"`
	RevocationID  string        `json:"revocationId"`
	OrderID       string        `json:"orderId"`
	EntitlementID string        `json:"entitlementId,omitempty"`
	CreatedAtMs   int64         `json:"createdAtMs"`
}

type AuthoritativeRewardRecord struct {
	OperationID string        `json:"operationId"`
	ScopeID     string        `json:"scopeId"`
	Source      string        `json:"source"`
	Grants      []RewardGrant `json:"grants"`
	CreatedAtMs int64         `json:"createdAtMs"`
}

type ProductCatalogItem struct {
	ProductID     string            `json:"productId"`
	Kind          string            `json:"kind"` // Consumable | NonConsumable | Subscription
	StoreSkus     map[string]string `json:"storeSkus,omitempty"`
	EntitlementID string            `json:"entitlementId,omitempty"`
	GrantItemID   string            `json:"grantItemId,omitempty"`
	GrantAmount   int64             `json:"grantAmount,omitempty"`
	Grants        []RewardGrant     `json:"grants,omitempty"`
	PriceUsd      float64           `json:"fallbackPriceUsd"`
	Currency      string            `json:"currency"`
}

// ClientProductCatalogItem is the redacted client-facing catalog view served by GET /v1/monetization/catalog.
// It intentionally omits server-only authoritative reward grants and entitlement definitions.
type ClientProductCatalogItem struct {
	ProductID        string            `json:"productId"`
	Kind             string            `json:"kind"`
	StoreSkus        map[string]string `json:"storeSkus,omitempty"`
	FallbackPriceUsd float64           `json:"fallbackPriceUsd"`
	Currency         string            `json:"currency"`
}

func validGrant(g RewardGrant) bool {
	return strings.TrimSpace(g.ItemID) != "" && g.Amount > 0 &&
		(g.Origin == "Paid" || g.Origin == "Free") &&
		(g.Authority == "Local" || g.Authority == "Authoritative")
}

// Normalize only at catalog ingestion. Never silently discard one line of a bundle.
func (p *ProductCatalogItem) normalizeGrants() error {
	if len(p.Grants) == 0 {
		if p.GrantItemID == "" && p.GrantAmount == 0 {
			return nil
		}
		p.Grants = []RewardGrant{{ItemID: p.GrantItemID, Amount: p.GrantAmount}}
	}
	grants := make([]RewardGrant, len(p.Grants))
	for i, g := range p.Grants {
		if g.Origin == "" {
			g.Origin = "Paid"
		}
		if g.Authority == "" {
			g.Authority = "Local"
		}
		if !validGrant(g) {
			return ErrInvalidArgument
		}
		grants[i] = g
	}
	p.Grants = grants
	p.GrantItemID, p.GrantAmount = grants[0].ItemID, grants[0].Amount
	return nil
}

func (p ProductCatalogItem) ExpectedStoreSku(storeID string) string {
	if p.StoreSkus != nil {
		if sku, ok := p.StoreSkus[storeID]; ok && strings.TrimSpace(sku) != "" {
			return strings.TrimSpace(sku)
		}
	}
	return p.ProductID
}

// ReceiptVerificationResult contains structured authoritative details returned by Apple/Google store receipt verification.
type ReceiptVerificationResult struct {
	VerifiedStoreSku      string
	ProviderTransactionID string
	PaidAmount            float64
	Currency              string
}

// ReceiptVerifier validates a third-party store receipt (Apple App Store Server API / Google Play Developer API)
// and returns the verified SKU + real transaction price/currency to prevent SKU substitution attacks.
type ReceiptVerifier func(storeID, productID, receiptToken string) (ReceiptVerificationResult, error)

// AuthoritativeRewardVerifier validates optional SSV (Server-Side Verification) proofs for rewarded ads or external offers.
type AuthoritativeRewardVerifier func(scopeID, operationID, source, verificationProof string, grants []RewardGrant) error

// Repository is the single persistence boundary implemented by SQLiteStore (durable file or :memory:).
type Repository interface {
	IssueSession(scopeID string) (string, error)
	// ResolveSession returns ErrNotFound only for missing or expired sessions.
	ResolveSession(token string) (string, error)
	GetSave(scopeID string) (CloudSaveRecord, bool, error)
	GetSaveBucket(scopeID, bucket string) (CloudSaveRecord, bool, error)
	PutSaveCAS(scopeID string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error)
	PutSaveBucketCAS(scopeID, bucket string, expectedVersion int64, payloadBase64 string) (CloudSaveRecord, error)
	MigrateGuest(fromScope, toScope, migrationID string) error
	VerifyReceiptFamilyA(scopeID, storeID, clientOrderID, productID, receiptToken string) (*OrderRecord, error)
	PrecreateOrderFamilyB(scopeID, storeID, productID, idempotencyKey string) (*OrderRecord, error)
	ConfirmOrderPushFamilyB(orderID string) (*OrderRecord, error)
	GetOrder(scopeID, orderID string) (*OrderRecord, error)
	GetOrderByIdempotencyKey(scopeID, idempotencyKey string) (*OrderRecord, error)
	ProcessRefund(scopeID, orderID, revocationID string) (bool, error)
	HasEntitlement(scopeID, entitlementID string) bool
	MonetizationState(scopeID string) ([]string, []RevocationRecord, error)
	ListClientCatalog() []ClientProductCatalogItem
	SetCatalog(items []ProductCatalogItem) error
	FulfillAuthoritativeReward(scopeID, operationID, source, verificationProof string, grants []RewardGrant) (*AuthoritativeRewardRecord, bool, error)
	GetWalletBalance(scopeID, itemID string) (int64, error)
	BindRouterMode(development bool)
	Close() error
}

func defaultCatalog() map[string]ProductCatalogItem {
	return map[string]ProductCatalogItem{
		"no_ads_pack": {
			ProductID:     "no_ads_pack",
			Kind:          "NonConsumable",
			StoreSkus:     map[string]string{"apple": "com.studio.orbitmerge.no_ads.ios", "google_play": "com.studio.orbitmerge.no_ads", "wechat_midas": "180", "douyin_pay": "dy_no_ads_180"},
			EntitlementID: "no_ads",
			GrantItemID:   "gems",
			GrantAmount:   100,
			Grants:        []RewardGrant{{ItemID: "gems", Amount: 100, Origin: "Paid", Authority: "Local"}},
			PriceUsd:      2.99,
			Currency:      "USD",
		},
		"starter_pack": {
			ProductID:     "starter_pack",
			Kind:          "NonConsumable",
			StoreSkus:     map[string]string{"apple": "com.studio.orbitmerge.starter.ios", "google_play": "com.studio.orbitmerge.starter", "wechat_midas": "120", "douyin_pay": "dy_starter_120"},
			EntitlementID: "starter_pack",
			GrantItemID:   "coins",
			GrantAmount:   2000,
			Grants: []RewardGrant{
				{ItemID: "coins", Amount: 2000, Origin: "Paid", Authority: "Local"},
				{ItemID: "gems", Amount: 50, Origin: "Paid", Authority: "Local"},
			},
			PriceUsd: 1.99,
			Currency: "USD",
		},
		"gems_500": {
			ProductID:   "gems_500",
			Kind:        "Consumable",
			StoreSkus:   map[string]string{"apple": "com.studio.orbitmerge.gems_500.ios", "google_play": "com.studio.orbitmerge.gems_500", "wechat_midas": "300", "douyin_pay": "dy_gems_500"},
			GrantItemID: "gems",
			GrantAmount: 500,
			Grants:      []RewardGrant{{ItemID: "gems", Amount: 500, Origin: "Paid", Authority: "Local"}},
			PriceUsd:    4.99,
			Currency:    "USD",
		},
	}
}

// LoadCatalogFromFile loads a server product catalog from either:
// 1. Rich BFF JSON array ([{ productId, kind, storeSkus, entitlementId, grants, fallbackPriceUsd, currency }]), or
// 2. Single-source ConfigPipeline ProductConfig.json table ([{ ProductId, Kind, AppleSku, GooglePlaySku, WeChatSku, DouyinSku, FallbackPriceUsd, CurrencyCode, ServerGrantItemId, ServerGrantAmount, ServerEntitlementId }]).
func LoadCatalogFromFile(path string) ([]ProductCatalogItem, error) {
	raw, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}
	return ParseCatalogJSON(raw)
}

func ParseCatalogJSON(raw []byte) ([]ProductCatalogItem, error) {
	var rawEntries []map[string]json.RawMessage
	if err := json.Unmarshal(raw, &rawEntries); err != nil {
		return nil, err
	}
	items := make([]ProductCatalogItem, 0, len(rawEntries))
	for _, entry := range rawEntries {
		var rich ProductCatalogItem
		blob, _ := json.Marshal(entry)
		if err := json.Unmarshal(blob, &rich); err != nil {
			return nil, err
		}

		// Support single-source ConfigPipeline PascalCase table columns (ProductConfig.json)
		var flat struct {
			ProductID           string  `json:"ProductId"`
			Kind                string  `json:"Kind"`
			AppleSku            string  `json:"AppleSku"`
			GooglePlaySku       string  `json:"GooglePlaySku"`
			WeChatSku           string  `json:"WeChatSku"`
			DouyinSku           string  `json:"DouyinSku"`
			FallbackPriceUsd    float64 `json:"FallbackPriceUsd"`
			CurrencyCode        string  `json:"CurrencyCode"`
			ServerGrantItemID   string  `json:"ServerGrantItemId"`
			ServerGrantAmount   int64   `json:"ServerGrantAmount"`
			ServerEntitlementID string  `json:"ServerEntitlementId"`
		}
		if err := json.Unmarshal(blob, &flat); err != nil {
			return nil, err
		}

		if rich.ProductID == "" {
			rich.ProductID = flat.ProductID
		}
		if rich.ProductID == "" {
			continue
		}
		if rich.Kind == "" {
			if flat.Kind != "" {
				rich.Kind = flat.Kind
			} else {
				rich.Kind = "Consumable"
			}
		}
		if rich.StoreSkus == nil {
			rich.StoreSkus = map[string]string{}
		}
		if flat.AppleSku != "" && rich.StoreSkus["apple"] == "" {
			rich.StoreSkus["apple"] = flat.AppleSku
		}
		if flat.GooglePlaySku != "" && rich.StoreSkus["google_play"] == "" {
			rich.StoreSkus["google_play"] = flat.GooglePlaySku
		}
		if flat.WeChatSku != "" && rich.StoreSkus["wechat_midas"] == "" {
			rich.StoreSkus["wechat_midas"] = flat.WeChatSku
		}
		if flat.DouyinSku != "" && rich.StoreSkus["douyin_pay"] == "" {
			rich.StoreSkus["douyin_pay"] = flat.DouyinSku
		}
		if rich.PriceUsd == 0 && flat.FallbackPriceUsd > 0 {
			rich.PriceUsd = flat.FallbackPriceUsd
		}
		if rich.Currency == "" {
			if flat.CurrencyCode != "" {
				rich.Currency = flat.CurrencyCode
			} else {
				rich.Currency = "USD"
			}
		}
		if rich.EntitlementID == "" {
			rich.EntitlementID = flat.ServerEntitlementID
		}
		if rich.GrantItemID == "" {
			rich.GrantItemID = flat.ServerGrantItemID
		}
		if rich.GrantAmount == 0 {
			rich.GrantAmount = flat.ServerGrantAmount
		}
		if err := rich.normalizeGrants(); err != nil {
			return nil, err
		}
		items = append(items, rich)
	}
	if len(items) == 0 {
		return nil, ErrInvalidArgument
	}
	return items, nil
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
