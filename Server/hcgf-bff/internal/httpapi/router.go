package httpapi

import (
	"crypto/subtle"
	"errors"
	"net/http"
	"strings"
	"time"

	"github.com/gin-gonic/gin"
	"github.com/hcgf/hcgf-bff/internal/store"
)

// IdentityVerifier validates a platform auth credential (WeChat code2session, Apple/Google ID token, etc.)
// and returns the authoritative player scopeId.
type IdentityVerifier func(scopeID, credential string) (string, error)

// SaveAuthorityVerifier authorizes an exact CAS write. Configuring it requires
// proof for ALL client saves, including requests that omit the authority header.
type SaveAuthorityVerifier func(scopeID, bucket string, expectedVersion int64, payloadBase64, proof string) error

type RouterConfig struct {
	WebhookSecret         string
	AllowInsecureDevAuth  bool
	IdentityVerifier      IdentityVerifier
	SaveAuthorityVerifier SaveAuthorityVerifier
	DevMeteorInterval     int
}

func verifySecret(provided, expected string) bool {
	// Fail CLOSED when secret is unconfigured!
	if expected == "" || provided == "" {
		return false
	}
	if len(provided) != len(expected) {
		return false
	}
	return subtle.ConstantTimeCompare([]byte(provided), []byte(expected)) == 1
}

// Send only stable public codes. A persistence failure must keep the order recoverable.
func writeStoreError(c *gin.Context, err error) {
	for _, group := range []struct {
		status int
		codes  []error
	}{
		{http.StatusBadRequest, []error{store.ErrInvalidArgument}},
		{http.StatusNotFound, []error{store.ErrNotFound}},
		{http.StatusConflict, []error{store.ErrWalletOverflow, store.ErrDuplicateReceipt, store.ErrGuestMigrated, store.ErrVersionConflict, store.ErrAlreadyOwned, store.ErrOrderPending, store.ErrOperationConflict}},
		{http.StatusForbidden, []error{store.ErrCrossPlatform, store.ErrVerificationFailed, store.ErrSkuMismatch}},
		{http.StatusNotImplemented, []error{store.ErrVerifierNotConfigured}},
	} {
		for _, code := range group.codes {
			if errors.Is(err, code) {
				c.JSON(group.status, gin.H{"error": code.Error()})
				return
			}
		}
	}
	storageFailure(c)
}

func storageFailure(c *gin.Context) {
	c.JSON(http.StatusServiceUnavailable, gin.H{"error": "storage_unavailable"})
}

// NewRouter is for isolated development fixtures only.
func NewRouter(st store.Repository, webhookSecret string) *gin.Engine {
	return NewRouterWithConfig(st, RouterConfig{
		WebhookSecret:        webhookSecret,
		AllowInsecureDevAuth: true,
	})
}

func NewRouterWithConfig(st store.Repository, cfg RouterConfig) *gin.Engine {
	st.BindRouterMode(cfg.AllowInsecureDevAuth)
	gin.SetMode(gin.ReleaseMode)
	r := gin.New()
	r.Use(gin.Recovery())

	r.GET("/healthz", func(c *gin.Context) {
		c.JSON(http.StatusOK, gin.H{"status": "ok", "service": "hcgf-bff"})
	})

	r.GET("/v1/time", func(c *gin.Context) {
		c.Header("Cache-Control", "no-store")
		c.JSON(http.StatusOK, gin.H{"serverUtcMs": time.Now().UnixMilli()})
	})

	r.POST("/v1/auth/session", func(c *gin.Context) {
		c.Request.Body = http.MaxBytesReader(c.Writer, c.Request.Body, 64<<10)
		var req struct {
			ScopeID    string `json:"scopeId"`
			Credential string `json:"credential"`
		}
		if err := c.ShouldBindJSON(&req); err != nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_json"})
			return
		}
		resolvedScope := req.ScopeID
		if cfg.IdentityVerifier != nil {
			verified, err := cfg.IdentityVerifier(req.ScopeID, req.Credential)
			if err != nil {
				c.JSON(http.StatusUnauthorized, gin.H{"error": "identity_verification_failed"})
				return
			}
			resolvedScope = verified
		} else if !cfg.AllowInsecureDevAuth {
			c.JSON(http.StatusNotImplemented, gin.H{"error": "identity_verifier_required"})
			return
		}
		resolvedScope = strings.TrimSpace(resolvedScope)
		tok, err := st.IssueSession(resolvedScope)
		if errors.Is(err, store.ErrInvalidArgument) {
			c.JSON(http.StatusBadRequest, gin.H{"error": store.ErrInvalidArgument.Error()})
			return
		}
		if err != nil {
			storageFailure(c)
			return
		}
		c.JSON(http.StatusOK, gin.H{"token": tok, "scopeId": resolvedScope})
	})

	auth := func(c *gin.Context) (string, bool) {
		hdr := c.GetHeader("Authorization")
		if !strings.HasPrefix(hdr, "Bearer ") {
			c.JSON(http.StatusUnauthorized, gin.H{"error": "unauthorized"})
			return "", false
		}
		tok := strings.TrimPrefix(hdr, "Bearer ")
		scope, err := st.ResolveSession(tok)
		if err != nil && !errors.Is(err, store.ErrNotFound) {
			storageFailure(c)
			return "", false
		}
		if err != nil {
			c.JSON(http.StatusUnauthorized, gin.H{"error": "unauthorized"})
			return "", false
		}
		return scope, true
	}

	// The sample uses the same bearer session as saves. Never register this
	// fixture (including its failure probe) on a production router.
	if cfg.AllowInsecureDevAuth {
		r.GET("/v1/dev/meteor", func(c *gin.Context) {
			c.Header("Cache-Control", "no-store")
			scope, ok := auth(c)
			if !ok {
				return
			}
			interval := cfg.DevMeteorInterval
			if interval == 0 {
				interval = 4
			}
			if c.Query("fault") == "503" || interval < 2 || interval > 6 {
				c.Status(http.StatusServiceUnavailable)
				return
			}
			c.JSON(http.StatusOK, gin.H{"scopeId": scope, "interval": interval})
		})
	}

	saveBucket := func(c *gin.Context, body string) (string, bool) {
		name := strings.TrimSpace(body)
		if name == "" {
			name = strings.TrimSpace(c.Query("bucket"))
		}
		if name == "" {
			return "HotProgress", true
		}
		switch {
		case strings.EqualFold(name, "HotProgress"):
			return "HotProgress", true
		case strings.EqualFold(name, "ColdArchive"):
			return "ColdArchive", true
		case strings.EqualFold(name, "Prefs"):
			return "Prefs", true
		case strings.EqualFold(name, "CommercialLedger"):
			return "CommercialLedger", true
		default:
			return "", false
		}
	}
	r.GET("/v1/save", func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		bucket, valid := saveBucket(c, "")
		if !valid {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_bucket"})
			return
		}
		rec, exists, err := st.GetSaveBucket(scope, bucket)
		if err != nil {
			if errors.Is(err, store.ErrGuestMigrated) {
				writeStoreError(c, err)
				return
			}
			storageFailure(c)
			return
		}
		if !exists {
			c.JSON(http.StatusOK, store.CloudSaveRecord{ScopeID: scope, Bucket: bucket, Version: 0})
			return
		}
		c.JSON(http.StatusOK, rec)
	})

	putSaveHandler := func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		c.Request.Body = http.MaxBytesReader(c.Writer, c.Request.Body, 2<<20) // 2 MB cap
		var req struct {
			Bucket          string  `json:"bucket"`
			ExpectedVersion *int64  `json:"expectedVersion"`
			PayloadBase64   *string `json:"payloadBase64"`
		}
		if err := c.ShouldBindJSON(&req); err != nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_json"})
			return
		}
		// Omitted or null fields must not turn into a first write or a blank overwrite.
		if req.ExpectedVersion == nil || *req.ExpectedVersion < 0 || req.PayloadBase64 == nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_save_request"})
			return
		}
		version, payload := *req.ExpectedVersion, *req.PayloadBase64
		bucket, valid := saveBucket(c, req.Bucket)
		if !valid {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_bucket"})
			return
		}
		if strings.EqualFold(bucket, "CommercialLedger") {
			c.JSON(http.StatusForbidden, gin.H{"error": "commercial_ledger_server_authoritative"})
			return
		}
		proofs := c.Request.Header.Values("X-Server-Authority-Token")
		if verify := cfg.SaveAuthorityVerifier; verify != nil || len(proofs) != 0 {
			if verify == nil || len(proofs) != 1 || strings.TrimSpace(proofs[0]) == "" ||
				verify(scope, bucket, version, payload, proofs[0]) != nil {
				c.JSON(http.StatusForbidden, gin.H{"error": "save_authority_required"})
				return
			}
		}
		rec, err := st.PutSaveBucketCAS(scope, bucket, version, payload)
		if errors.Is(err, store.ErrVersionConflict) {
			c.JSON(http.StatusConflict, gin.H{"error": "version_conflict", "remote": rec})
			return
		}
		if err != nil {
			writeStoreError(c, err)
			return
		}
		c.JSON(http.StatusOK, rec)
	}
	r.PUT("/v1/save", putSaveHandler)
	r.POST("/v1/save", putSaveHandler)

	r.GET("/v1/monetization/catalog", func(c *gin.Context) {
		c.JSON(http.StatusOK, gin.H{"products": st.ListClientCatalog()})
	})

	entitlementStateHandler := func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		rights, events, err := st.MonetizationState(scope)
		if err != nil {
			if errors.Is(err, store.ErrGuestMigrated) {
				writeStoreError(c, err)
				return
			}
			storageFailure(c)
			return
		}
		c.JSON(http.StatusOK, gin.H{"scopeId": scope, "entitlements": rights, "revocations": events})
	}
	r.GET("/v1/account/entitlements", entitlementStateHandler)
	r.GET("/v1/monetization/state", entitlementStateHandler)

	r.POST("/v1/monetization/rewards/fulfill", func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		c.Request.Body = http.MaxBytesReader(c.Writer, c.Request.Body, 128<<10)
		var req struct {
			OperationID       string              `json:"operationId"`
			Source            string              `json:"source"`
			VerificationProof string              `json:"verificationProof"`
			Grants            []store.RewardGrant `json:"grants"`
		}
		if err := c.ShouldBindJSON(&req); err != nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_json"})
			return
		}
		rec, newlyGranted, err := st.FulfillAuthoritativeReward(scope, req.OperationID, req.Source, req.VerificationProof, req.Grants)
		if err != nil {
			writeStoreError(c, err)
			return
		}
		c.JSON(http.StatusOK, gin.H{
			"operationId":  rec.OperationID,
			"scopeId":      rec.ScopeID,
			"source":       rec.Source,
			"grants":       rec.Grants,
			"newlyGranted": newlyGranted,
			"createdAtMs":  rec.CreatedAtMs,
		})
	})

	r.GET("/v1/wallet/:itemId", func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		itemID := c.Param("itemId")
		balance, err := st.GetWalletBalance(scope, itemID)
		if err != nil {
			if errors.Is(err, store.ErrGuestMigrated) {
				writeStoreError(c, err)
				return
			}
			storageFailure(c)
			return
		}
		c.JSON(http.StatusOK, gin.H{"scopeId": scope, "itemId": itemID, "balance": balance})
	})

	r.POST("/v1/account/migrate-guest", func(c *gin.Context) {
		toScope, ok := auth(c)
		if !ok {
			return
		}
		c.Request.Body = http.MaxBytesReader(c.Writer, c.Request.Body, 64<<10)
		var req struct {
			FromGuestScopeID string `json:"fromGuestScopeId"`
			FromGuestToken   string `json:"fromGuestToken"`
			MigrationID      string `json:"migrationId"`
		}
		if err := c.ShouldBindJSON(&req); err != nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_json"})
			return
		}
		// Anti-takeover guard: caller MUST prove ownership of fromGuestScopeId via a valid session token!
		guestScope, err := st.ResolveSession(strings.TrimSpace(req.FromGuestToken))
		if err != nil && !errors.Is(err, store.ErrNotFound) {
			storageFailure(c)
			return
		}
		if err != nil || guestScope != strings.TrimSpace(req.FromGuestScopeID) {
			c.JSON(http.StatusUnauthorized, gin.H{"error": "guest_session_proof_required"})
			return
		}
		if err := st.MigrateGuest(req.FromGuestScopeID, toScope, req.MigrationID); err != nil {
			writeStoreError(c, err)
			return
		}
		c.JSON(http.StatusOK, gin.H{"status": "migrated", "migrationId": strings.TrimSpace(req.MigrationID),
			"fromGuestScopeId": guestScope, "toAuthScopeId": toScope})
	})

	// Protocol Family A: ReceiptPull (Apple / Google)
	r.POST("/v1/iap/verify-receipt", func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		c.Request.Body = http.MaxBytesReader(c.Writer, c.Request.Body, 256<<10)
		var req struct {
			StoreID       string `json:"storeId"`
			ClientOrderID string `json:"clientOrderId"`
			ProductID     string `json:"productId"`
			ReceiptToken  string `json:"receiptToken"`
		}
		if err := c.ShouldBindJSON(&req); err != nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_json"})
			return
		}
		ord, err := st.VerifyReceiptFamilyA(scope, req.StoreID, req.ClientOrderID, req.ProductID, req.ReceiptToken)
		if err != nil {
			writeStoreError(c, err)
			return
		}
		c.JSON(http.StatusOK, ord)
	})

	// Protocol Family B: OrderPrecreatePushPoll (WeChat Midas / Douyin)
	r.POST("/v1/iap/precreate", func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		c.Request.Body = http.MaxBytesReader(c.Writer, c.Request.Body, 64<<10)
		var req struct {
			StoreID        string `json:"storeId"`
			ProductID      string `json:"productId"`
			IdempotencyKey string `json:"idempotencyKey"`
		}
		if err := c.ShouldBindJSON(&req); err != nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_json"})
			return
		}
		idemKey := strings.TrimSpace(c.GetHeader("Idempotency-Key"))
		if idemKey == "" {
			idemKey = strings.TrimSpace(req.IdempotencyKey)
		}
		ord, err := st.PrecreateOrderFamilyB(scope, req.StoreID, req.ProductID, idemKey)
		if err != nil {
			writeStoreError(c, err)
			return
		}
		c.JSON(http.StatusOK, ord)
	})

	r.POST("/v1/iap/webhook/push", func(c *gin.Context) {
		if !verifySecret(c.GetHeader("X-Webhook-Secret"), cfg.WebhookSecret) {
			c.JSON(http.StatusForbidden, gin.H{"error": "invalid_webhook_secret"})
			return
		}
		c.Request.Body = http.MaxBytesReader(c.Writer, c.Request.Body, 64<<10)
		var req struct {
			OrderID string `json:"orderId"`
		}
		if err := c.ShouldBindJSON(&req); err != nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_json"})
			return
		}
		ord, err := st.ConfirmOrderPushFamilyB(req.OrderID)
		if err != nil {
			writeStoreError(c, err)
			return
		}
		c.JSON(http.StatusOK, ord)
	})

	r.GET("/v1/iap/reservations/:idempotencyKey", func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		ord, err := st.GetOrderByIdempotencyKey(scope, c.Param("idempotencyKey"))
		if err != nil {
			switch {
			case errors.Is(err, store.ErrNotFound):
				c.JSON(http.StatusNotFound, gin.H{"error": "reservation_not_found"})
			case errors.Is(err, store.ErrGuestMigrated), errors.Is(err, store.ErrInvalidArgument):
				writeStoreError(c, err)
			default:
				storageFailure(c)
			}
			return
		}
		c.JSON(http.StatusOK, ord)
	})

	r.GET("/v1/iap/orders/:orderId", func(c *gin.Context) {
		scope, ok := auth(c)
		if !ok {
			return
		}
		ord, err := st.GetOrder(scope, c.Param("orderId"))
		if err != nil {
			switch {
			case errors.Is(err, store.ErrNotFound):
				c.JSON(http.StatusNotFound, gin.H{"error": "order_not_found"})
			case errors.Is(err, store.ErrGuestMigrated):
				writeStoreError(c, err)
			default:
				storageFailure(c)
			}
			return
		}
		c.JSON(http.StatusOK, ord)
	})

	// Server-to-server / admin refund revocation endpoint (protected by constant-time webhook secret)
	r.POST("/v1/iap/refund", func(c *gin.Context) {
		if !verifySecret(c.GetHeader("X-Webhook-Secret"), cfg.WebhookSecret) {
			c.JSON(http.StatusForbidden, gin.H{"error": "invalid_webhook_secret"})
			return
		}
		c.Request.Body = http.MaxBytesReader(c.Writer, c.Request.Body, 64<<10)
		var req struct {
			ScopeID      string `json:"scopeId"`
			OrderID      string `json:"orderId"`
			RevocationID string `json:"revocationId"`
		}
		if err := c.ShouldBindJSON(&req); err != nil {
			c.JSON(http.StatusBadRequest, gin.H{"error": "invalid_json"})
			return
		}
		scope := req.ScopeID
		if scope == "" {
			if hdr := c.GetHeader("Authorization"); strings.HasPrefix(hdr, "Bearer ") {
				resolved, err := st.ResolveSession(strings.TrimPrefix(hdr, "Bearer "))
				if err != nil && !errors.Is(err, store.ErrNotFound) {
					storageFailure(c)
					return
				}
				if err == nil {
					scope = resolved
				}
			}
		}
		newlyRevoked, err := st.ProcessRefund(scope, req.OrderID, req.RevocationID)
		if err != nil {
			writeStoreError(c, err)
			return
		}
		c.JSON(http.StatusOK, gin.H{"status": "refunded", "newlyRevoked": newlyRevoked})
	})

	return r
}
