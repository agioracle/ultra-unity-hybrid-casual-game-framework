package httpapi

import (
	"bytes"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"testing"

	"github.com/hcgf/hcgf-bff/internal/store"
)

func doJSON(t *testing.T, r http.Handler, method, path, token string, body any, extraHeaders ...[2]string) *httptest.ResponseRecorder {
	t.Helper()
	var buf bytes.Buffer
	if body != nil {
		if err := json.NewEncoder(&buf).Encode(body); err != nil {
			t.Fatalf("encode: %v", err)
		}
	}
	req := httptest.NewRequest(method, path, &buf)
	req.Header.Set("Content-Type", "application/json")
	if token != "" {
		req.Header.Set("Authorization", "Bearer "+token)
	}
	for _, h := range extraHeaders {
		req.Header.Set(h[0], h[1])
	}
	rec := httptest.NewRecorder()
	r.ServeHTTP(rec, req)
	return rec
}

func issueToken(t *testing.T, r http.Handler, scopeID string) string {
	t.Helper()
	res := doJSON(t, r, "POST", "/v1/auth/session", "", map[string]string{"scopeId": scopeID})
	if res.Code != http.StatusOK {
		t.Fatalf("session failed: %d %s", res.Code, res.Body.String())
	}
	var out struct {
		Token string `json:"token"`
	}
	_ = json.Unmarshal(res.Body.Bytes(), &out)
	return out.Token
}

func TestCloudSaveCAS_And_409Conflict(t *testing.T) {
	st := store.NewMemoryStore()
	r := NewRouter(st, "sec")
	tok := issueToken(t, r, "com.studio.ultra|app|p1")

	res1 := doJSON(t, r, "PUT", "/v1/save", tok, map[string]any{"expectedVersion": 0, "payloadBase64": "AQID"})
	if res1.Code != http.StatusOK {
		t.Fatalf("expected 200, got %d", res1.Code)
	}

	resConflict := doJSON(t, r, "PUT", "/v1/save", tok, map[string]any{"expectedVersion": 0, "payloadBase64": "BAUG"})
	if resConflict.Code != http.StatusConflict {
		t.Fatalf("expected 409 Conflict, got %d", resConflict.Code)
	}

	res2 := doJSON(t, r, "PUT", "/v1/save", tok, map[string]any{"expectedVersion": 1, "payloadBase64": "BAUG"})
	if res2.Code != http.StatusOK {
		t.Fatalf("expected 200 on version 1, got %d", res2.Code)
	}
}

func TestGuestMigration_SamePlatformAllowed_CrossPlatformRejected(t *testing.T) {
	st := store.NewMemoryStore()
	r := NewRouter(st, "sec")
	guestTok := issueToken(t, r, "com.studio.ultra|wx|guest_1")
	doJSON(t, r, "PUT", "/v1/save", guestTok, map[string]any{"expectedVersion": 0, "payloadBase64": "R1VFU1Q="})

	// Missing guest token MUST be rejected with 401 Unauthorized (anti-takeover guard!)
	hijack := doJSON(t, r, "POST", "/v1/account/migrate-guest", issueToken(t, r, "com.studio.ultra|wx|attacker_1"), map[string]any{
		"fromGuestScopeId": "com.studio.ultra|wx|guest_1", "migrationId": "mig_hijack",
	})
	if hijack.Code != http.StatusUnauthorized {
		t.Fatalf("expected 401 when fromGuestToken is missing, got %d", hijack.Code)
	}

	appTok := issueToken(t, r, "com.studio.ultra|app|auth_1")
	bad := doJSON(t, r, "POST", "/v1/account/migrate-guest", appTok, map[string]any{
		"fromGuestScopeId": "com.studio.ultra|wx|guest_1", "fromGuestToken": guestTok, "migrationId": "mig_bad",
	})
	if bad.Code != http.StatusForbidden {
		t.Fatalf("expected 403 cross-platform forbidden, got %d", bad.Code)
	}

	wxAuthTok := issueToken(t, r, "com.studio.ultra|wx|auth_1")
	ok := doJSON(t, r, "POST", "/v1/account/migrate-guest", wxAuthTok, map[string]any{
		"fromGuestScopeId": "com.studio.ultra|wx|guest_1", "fromGuestToken": guestTok, "migrationId": "mig_1",
	})
	if ok.Code != http.StatusOK {
		t.Fatalf("expected 200 migration, got %d", ok.Code)
	}
	get := doJSON(t, r, "GET", "/v1/save", wxAuthTok, nil)
	if !bytes.Contains(get.Body.Bytes(), []byte("R1VFU1Q=")) {
		t.Fatalf("migrated payload missing: %s", get.Body.String())
	}

	// Tombstoned guest cannot be migrated again to a second account
	wxAuthTok2 := issueToken(t, r, "com.studio.ultra|wx|auth_2")
	dup := doJSON(t, r, "POST", "/v1/account/migrate-guest", wxAuthTok2, map[string]any{
		"fromGuestScopeId": "com.studio.ultra|wx|guest_1", "fromGuestToken": guestTok, "migrationId": "mig_2",
	})
	if dup.Code != http.StatusConflict {
		t.Fatalf("expected 409 on migrating tombstoned guest to different account, got %d", dup.Code)
	}
}

func TestCrossPlatformMigrationRejected_ClientDoubleUnderscoreFormat(t *testing.T) {
	dbPath := t.TempDir() + "/migrate_dunder.sqlite"
	st, err := store.NewSQLiteStore(dbPath)
	if err != nil {
		t.Fatalf("open sqlite: %v", err)
	}
	defer func() { _ = st.Close() }()
	r := NewRouter(st, "sec_dunder")

	guestScope := "com.studio.ultra__wx__guest_99"
	guestTok := issueToken(t, r, guestScope)
	doJSON(t, r, "PUT", "/v1/save", guestTok, map[string]any{"expectedVersion": 0, "payloadBase64": "RFVOREVS"})
	iap := doJSON(t, r, "POST", "/v1/iap/verify-receipt", guestTok, map[string]any{
		"storeId": "wechat", "productId": "no_ads_pack", "receiptToken": "rcpt_dunder_1",
	})
	var ord store.OrderRecord
	_ = json.Unmarshal(iap.Body.Bytes(), &ord)

	// Cross-platform with real C# PlatformScope.StorageId delimiter "__" MUST return 403!
	appTok := issueToken(t, r, "com.studio.ultra__app__auth_99")
	bad := doJSON(t, r, "POST", "/v1/account/migrate-guest", appTok, map[string]any{
		"fromGuestScopeId": guestScope, "fromGuestToken": guestTok, "migrationId": "mig_dunder_bad",
	})
	if bad.Code != http.StatusForbidden {
		t.Fatalf("expected 403 cross-platform forbidden for __ scope, got %d %s", bad.Code, bad.Body.String())
	}

	// Same-platform "__" migration succeeds, transfers save + entitlement + wallet + iap_orders, and tombstones guest
	wxAuthScope := "com.studio.ultra__wx__auth_99"
	wxTok := issueToken(t, r, wxAuthScope)
	ok := doJSON(t, r, "POST", "/v1/account/migrate-guest", wxTok, map[string]any{
		"fromGuestScopeId": guestScope, "fromGuestToken": guestTok, "migrationId": "mig_dunder_ok",
	})
	if ok.Code != http.StatusOK {
		t.Fatalf("expected 200 same-platform __ migration, got %d %s", ok.Code, ok.Body.String())
	}
	if !st.HasEntitlement(wxAuthScope, "no_ads") || st.HasEntitlement(guestScope, "no_ads") {
		t.Fatalf("entitlement did not transfer cleanly")
	}
	if st.GetWalletBalance(wxAuthScope, "gems") != 100 || st.GetWalletBalance(guestScope, "gems") != 0 {
		t.Fatalf("wallet balance did not transfer cleanly")
	}
	getOrd := doJSON(t, r, "GET", "/v1/iap/orders/"+ord.OrderID, wxTok, nil)
	if getOrd.Code != http.StatusOK {
		t.Fatalf("iap_order did not transfer to authenticated scope: %d", getOrd.Code)
	}
}

func TestDualProtocolIAP_FamilyA_FamilyB_And_RefundRevocation(t *testing.T) {
	st := store.NewMemoryStore()
	r := NewRouter(st, "secret123")
	scope := "com.studio.ultra|app|buyer_1"
	tok := issueToken(t, r, scope)

	// 1. Protocol Family A: ReceiptPull + idempotent replay + real price/currency + authoritative wallet credit
	rA1 := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tok, map[string]any{
		"storeId": "apple", "productId": "no_ads_pack", "receiptToken": "rcpt_001",
	})
	if rA1.Code != http.StatusOK {
		t.Fatalf("Family A failed: %d", rA1.Code)
	}
	var ordA store.OrderRecord
	_ = json.Unmarshal(rA1.Body.Bytes(), &ordA)
	if ordA.Status != "PAID" || ordA.EntitlementID != "no_ads" || ordA.PriceUsd <= 0 || ordA.Currency != "USD" {
		t.Fatalf("unexpected Family A order: %+v", ordA)
	}
	if st.GetWalletBalance(scope, "gems") != 100 {
		t.Fatalf("expected 100 gems in authoritative wallet, got %d", st.GetWalletBalance(scope, "gems"))
	}
	rA2 := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tok, map[string]any{
		"storeId": "apple", "productId": "no_ads_pack", "receiptToken": "rcpt_001",
	})
	var ordA2 store.OrderRecord
	_ = json.Unmarshal(rA2.Body.Bytes(), &ordA2)
	if ordA2.OrderID != ordA.OrderID {
		t.Fatalf("Family A replay must return same orderId")
	}

	// 2. Protocol Family B: Precreate -> Pending Poll -> Webhook Push -> Paid Poll
	pre := doJSON(t, r, "POST", "/v1/iap/precreate", tok, map[string]any{
		"storeId": "wechat_midas", "productId": "gems_500",
	})
	var ordB store.OrderRecord
	_ = json.Unmarshal(pre.Body.Bytes(), &ordB)
	if ordB.Status != "PENDING" {
		t.Fatalf("expected PENDING, got %s", ordB.Status)
	}
	badPush := doJSON(t, r, "POST", "/v1/iap/webhook/push", "", map[string]any{"orderId": ordB.OrderID})
	if badPush.Code != http.StatusForbidden {
		t.Fatalf("webhook without secret must return 403, got %d", badPush.Code)
	}
	okPush := doJSON(t, r, "POST", "/v1/iap/webhook/push", "", map[string]any{"orderId": ordB.OrderID}, [2]string{"X-Webhook-Secret", "secret123"})
	if okPush.Code != http.StatusOK {
		t.Fatalf("webhook push failed: %d", okPush.Code)
	}
	poll := doJSON(t, r, "GET", "/v1/iap/orders/"+ordB.OrderID, tok, nil)
	var ordBAfter store.OrderRecord
	_ = json.Unmarshal(poll.Body.Bytes(), &ordBAfter)
	if ordBAfter.Status != "PAID" || ordBAfter.GrantAmount != 500 || st.GetWalletBalance(scope, "gems") != 600 {
		t.Fatalf("expected PAID 500 gems (total 600), got %+v wallet=%d", ordBAfter, st.GetWalletBalance(scope, "gems"))
	}

	// 3. Refund revocation requires webhook/admin secret, revokes entitlement + claws back wallet & replays idempotently
	unauthRef := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_unauth"})
	if unauthRef.Code != http.StatusForbidden {
		t.Fatalf("refund without webhook secret MUST return 403, got %d", unauthRef.Code)
	}
	ref1 := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_1"}, [2]string{"X-Webhook-Secret", "secret123"})
	if ref1.Code != http.StatusOK || st.HasEntitlement(scope, "no_ads") || st.GetWalletBalance(scope, "gems") != 500 {
		t.Fatalf("refund did not revoke no_ads or clawback 100 gems (wallet=%d)", st.GetWalletBalance(scope, "gems"))
	}
	ref2 := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_1"}, [2]string{"X-Webhook-Secret", "secret123"})
	if ref2.Code != http.StatusOK || !bytes.Contains(ref2.Body.Bytes(), []byte(`"newlyRevoked":false`)) {
		t.Fatalf("refund replay not idempotent: %s", ref2.Body.String())
	}
}

func TestSQLitePersistenceAcrossRestart(t *testing.T) {
	dbPath := t.TempDir() + "/hcgf-bff.sqlite"

	// Boot 1: write session, CAS save via POST /v1/save, Family A IAP
	st1, err := store.NewSQLiteStore(dbPath)
	if err != nil {
		t.Fatalf("open sqlite boot1: %v", err)
	}
	r1 := NewRouter(st1, "sec_sqlite")
	scope := "com.studio.ultra|app|persist_p1"
	tok := issueToken(t, r1, scope)

	saveRes := doJSON(t, r1, "POST", "/v1/save", tok, map[string]any{"expectedVersion": 0, "payloadBase64": "UEVSU0lTVA=="})
	if saveRes.Code != http.StatusOK {
		t.Fatalf("POST /v1/save failed: %d %s", saveRes.Code, saveRes.Body.String())
	}
	staleRes := doJSON(t, r1, "POST", "/v1/save", tok, map[string]any{"expectedVersion": 0, "payloadBase64": "U1RBTEU="})
	if staleRes.Code != http.StatusConflict {
		t.Fatalf("expected 409 on stale POST /v1/save, got %d", staleRes.Code)
	}

	iapA := doJSON(t, r1, "POST", "/v1/iap/verify-receipt", tok, map[string]any{
		"storeId": "apple", "productId": "no_ads_pack", "receiptToken": "sqlite_rcpt_1",
	})
	if iapA.Code != http.StatusOK {
		t.Fatalf("sqlite Family A failed: %d", iapA.Code)
	}
	var ordA store.OrderRecord
	_ = json.Unmarshal(iapA.Body.Bytes(), &ordA)
	if !st1.HasEntitlement(scope, "no_ads") || st1.GetWalletBalance(scope, "gems") != 100 {
		t.Fatalf("expected no_ads entitlement & 100 gems in sqlite boot1")
	}
	if err := st1.Close(); err != nil {
		t.Fatalf("close sqlite boot1: %v", err)
	}

	// Boot 2: reopen same SQLite file -> token, save payload, order, wallet & entitlement MUST survive restart!
	st2, err := store.NewSQLiteStore(dbPath)
	if err != nil {
		t.Fatalf("open sqlite boot2: %v", err)
	}
	defer func() { _ = st2.Close() }()
	r2 := NewRouter(st2, "sec_sqlite")

	getSave := doJSON(t, r2, "GET", "/v1/save", tok, nil)
	if getSave.Code != http.StatusOK || !bytes.Contains(getSave.Body.Bytes(), []byte("UEVSU0lTVA==")) {
		t.Fatalf("cloud save did not persist across SQLite restart: %d %s", getSave.Code, getSave.Body.String())
	}
	getOrd := doJSON(t, r2, "GET", "/v1/iap/orders/"+ordA.OrderID, tok, nil)
	if getOrd.Code != http.StatusOK || !bytes.Contains(getOrd.Body.Bytes(), []byte(`"status":"PAID"`)) {
		t.Fatalf("order did not persist across SQLite restart: %d %s", getOrd.Code, getOrd.Body.String())
	}
	if !st2.HasEntitlement(scope, "no_ads") || st2.GetWalletBalance(scope, "gems") != 100 {
		t.Fatalf("entitlement/wallet did not persist across SQLite restart")
	}

	// Refund persists, revokes entitlement, and claws back wallet gems
	ref := doJSON(t, r2, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "sqlite_rev_1"}, [2]string{"X-Webhook-Secret", "sec_sqlite"})
	if ref.Code != http.StatusOK || st2.HasEntitlement(scope, "no_ads") || st2.GetWalletBalance(scope, "gems") != 0 {
		t.Fatalf("sqlite refund revocation/clawback failed: %d %s wallet=%d", ref.Code, ref.Body.String(), st2.GetWalletBalance(scope, "gems"))
	}
}

func TestSecurityHardening_FailClosedWebhook_CrossAccountReplay_RefundStateMachine_And_MigrationGuards(t *testing.T) {
	st := store.NewMemoryStore()
	defer func() { _ = st.Close() }()

	// 1. Empty webhook secret MUST fail closed (403)
	rNoSecret := NewRouterWithConfig(st, RouterConfig{WebhookSecret: "", AllowInsecureDevAuth: false})
	if res := doJSON(t, rNoSecret, "POST", "/v1/auth/session", "", map[string]string{"scopeId": "g1|app|p1"}); res.Code != http.StatusNotImplemented {
		t.Fatalf("expected 501 when AllowInsecureDevAuth=false and no IdentityVerifier, got %d", res.Code)
	}
	if res := doJSON(t, rNoSecret, "POST", "/v1/iap/webhook/push", "", map[string]any{"orderId": "ordB_x"}); res.Code != http.StatusForbidden {
		t.Fatalf("empty webhook secret must fail closed with 403, got %d", res.Code)
	}

	// 2. Cross-account receipt replay MUST return 409 Conflict
	r := NewRouter(st, "prod_secret")
	tokA := issueToken(t, r, "com.studio.g1__app__playerA")
	tokB := issueToken(t, r, "com.studio.g1__app__playerB")

	resA := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tokA, map[string]any{
		"storeId": "apple", "clientOrderId": "cli_1", "productId": "no_ads_pack", "receiptToken": "shared_rcpt_999",
	})
	if resA.Code != http.StatusOK {
		t.Fatalf("playerA verify failed: %d", resA.Code)
	}
	var ordA store.OrderRecord
	_ = json.Unmarshal(resA.Body.Bytes(), &ordA)
	if ordA.ClientOrderID != "cli_1" {
		t.Fatalf("clientOrderId not persisted: %+v", ordA)
	}

	resB := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tokB, map[string]any{
		"storeId": "apple", "productId": "no_ads_pack", "receiptToken": "shared_rcpt_999",
	})
	if resB.Code != http.StatusConflict {
		t.Fatalf("cross-account receipt replay MUST return 409 Conflict, got %d %s", resB.Code, resB.Body.String())
	}

	// 3. Refund state-machine: PENDING order refund cancels without clawback; double refund with new revocationId does NOT double-clawback
	pre := doJSON(t, r, "POST", "/v1/iap/precreate", tokA, map[string]any{"storeId": "wechat_midas", "productId": "gems_500"})
	var ordPending store.OrderRecord
	_ = json.Unmarshal(pre.Body.Bytes(), &ordPending)
	refPend := doJSON(t, r, "POST", "/v1/iap/refund", tokA, map[string]any{"orderId": ordPending.OrderID, "revocationId": "rev_pend"}, [2]string{"X-Webhook-Secret", "prod_secret"})
	if refPend.Code != http.StatusOK || st.GetWalletBalance("com.studio.g1__app__playerA", "gems") != 100 {
		t.Fatalf("refunding PENDING order must NOT claw back existing 100 gems, wallet=%d", st.GetWalletBalance("com.studio.g1__app__playerA", "gems"))
	}

	// Give playerA another paid order (500 gems -> total 600), then refund ordA TWICE with DIFFERENT revocationIds -> must deduct 100 only ONCE (500 left)!
	_ = doJSON(t, r, "POST", "/v1/iap/verify-receipt", tokA, map[string]any{"storeId": "apple", "productId": "gems_500", "receiptToken": "rcpt_500"})
	_ = doJSON(t, r, "POST", "/v1/iap/refund", tokA, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_first"}, [2]string{"X-Webhook-Secret", "prod_secret"})
	_ = doJSON(t, r, "POST", "/v1/iap/refund", tokA, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_second_different_id"}, [2]string{"X-Webhook-Secret", "prod_secret"})
	if bal := st.GetWalletBalance("com.studio.g1__app__playerA", "gems"); bal != 500 {
		t.Fatalf("double refund with different revocationId double-clawed wallet: expected 500, got %d", bal)
	}

	// 4. Wallet GET endpoint
	wRes := doJSON(t, r, "GET", "/v1/wallet/gems", tokA, nil)
	if wRes.Code != http.StatusOK || !bytes.Contains(wRes.Body.Bytes(), []byte(`"balance":500`)) {
		t.Fatalf("GET /v1/wallet/gems failed: %d %s", wRes.Code, wRes.Body.String())
	}

	// 5. Self-migration rejected (400) & cross-game migration rejected (403)
	selfMig := doJSON(t, r, "POST", "/v1/account/migrate-guest", tokA, map[string]any{
		"fromGuestScopeId": "com.studio.g1__app__playerA", "fromGuestToken": tokA, "migrationId": "mig_self",
	})
	if selfMig.Code != http.StatusBadRequest {
		t.Fatalf("self-migration must return 400, got %d", selfMig.Code)
	}
	otherGameTok := issueToken(t, r, "com.studio.g2__app__playerA")
	crossGame := doJSON(t, r, "POST", "/v1/account/migrate-guest", otherGameTok, map[string]any{
		"fromGuestScopeId": "com.studio.g1__app__playerA", "fromGuestToken": tokA, "migrationId": "mig_cross_game",
	})
	if crossGame.Code != http.StatusForbidden {
		t.Fatalf("cross-game migration must return 403, got %d", crossGame.Code)
	}

	// 6. Production mode without ReceiptVerifier MUST return 501 (never accept forged receipts!)
	stProd := store.NewMemoryStore()
	defer func() { _ = stProd.Close() }()
	rProd := NewRouterWithConfig(stProd, RouterConfig{
		WebhookSecret:        "prod_sec",
		AllowInsecureDevAuth: false,
		IdentityVerifier:     func(scopeID, cred string) (string, error) { return scopeID, nil },
	})
	prodTok := issueToken(t, rProd, "com.studio.g1__app__prod_p1")
	forged := doJSON(t, rProd, "POST", "/v1/iap/verify-receipt", prodTok, map[string]any{
		"storeId": "apple", "productId": "no_ads_pack", "receiptToken": "forged_rcpt",
	})
	if forged.Code != http.StatusNotImplemented {
		t.Fatalf("production mode without ReceiptVerifier MUST return 501, got %d %s", forged.Code, forged.Body.String())
	}

	// 7. Bucket-scoped cloud save isolation + CommercialLedger client write rejection + /v1/time + /v1/account/entitlements
	hotRes := doJSON(t, r, "POST", "/v1/save", tokA, map[string]any{"bucket": "HotProgress", "expectedVersion": 0, "payloadBase64": "SE9U"})
	coldRes := doJSON(t, r, "POST", "/v1/save", tokA, map[string]any{"bucket": "ColdArchive", "expectedVersion": 0, "payloadBase64": "Q09MRA=="})
	commRes := doJSON(t, r, "POST", "/v1/save", tokA, map[string]any{"bucket": "CommercialLedger", "expectedVersion": 0, "payloadBase64": "QkFE"})
	if hotRes.Code != http.StatusOK || coldRes.Code != http.StatusOK || commRes.Code != http.StatusForbidden {
		t.Fatalf("bucket isolation failed: hot=%d cold=%d comm=%d", hotRes.Code, coldRes.Code, commRes.Code)
	}
	getHot := doJSON(t, r, "GET", "/v1/save?bucket=HotProgress", tokA, nil)
	getCold := doJSON(t, r, "GET", "/v1/save?bucket=ColdArchive", tokA, nil)
	if !bytes.Contains(getHot.Body.Bytes(), []byte("SE9U")) || !bytes.Contains(getCold.Body.Bytes(), []byte("Q09MRA==")) {
		t.Fatalf("bucket payloads collided: hot=%s cold=%s", getHot.Body.String(), getCold.Body.String())
	}
	timeRes := doJSON(t, r, "GET", "/v1/time", "", nil)
	if timeRes.Code != http.StatusOK || !bytes.Contains(timeRes.Body.Bytes(), []byte(`"serverUtcMs"`)) {
		t.Fatalf("GET /v1/time failed: %d %s", timeRes.Code, timeRes.Body.String())
	}
	entRes := doJSON(t, r, "GET", "/v1/account/entitlements", tokA, nil)
	if entRes.Code != http.StatusOK || !bytes.Contains(entRes.Body.Bytes(), []byte(`"entitlements"`)) {
		t.Fatalf("GET /v1/account/entitlements failed: %d %s", entRes.Code, entRes.Body.String())
	}
}

func TestMonetizationV2_Catalog_MultiGrant_SkuGuard_PrecreateIdempotency_RevocationSync_And_AuthoritativeRewards(t *testing.T) {
	st := store.NewMemoryStore()
	defer func() { _ = st.Close() }()

	// 1. Load external single-source ProductConfig.json table & verify redacted /v1/monetization/catalog
	flatTable := `[
		{"ProductId":"no_ads_pack","Kind":"NonConsumable","AppleSku":"ios.no_ads","WeChatSku":"180","FallbackPriceUsd":2.99,"CurrencyCode":"USD","ServerGrantItemId":"gems","ServerGrantAmount":100,"ServerEntitlementId":"no_ads"},
		{"ProductId":"mega_bundle","Kind":"Consumable","AppleSku":"ios.mega","WeChatSku":"600","FallbackPriceUsd":9.99,"CurrencyCode":"USD","grants":[{"itemId":"gems","amount":500,"origin":"Paid","authority":"Local"},{"itemId":"coins","amount":5000,"origin":"Paid","authority":"Local"}]}
	]`
	parsedItems, err := store.ParseCatalogJSON([]byte(flatTable))
	if err != nil {
		t.Fatalf("ParseCatalogJSON failed: %v", err)
	}
	if err := st.SetCatalog(parsedItems); err != nil {
		t.Fatalf("SetCatalog failed: %v", err)
	}

	r := NewRouter(st, "v2_secret")
	catRes := doJSON(t, r, "GET", "/v1/monetization/catalog", "", nil)
	if catRes.Code != http.StatusOK {
		t.Fatalf("GET /v1/monetization/catalog failed: %d %s", catRes.Code, catRes.Body.String())
	}
	if bytes.Contains(catRes.Body.Bytes(), []byte("ServerGrant")) || bytes.Contains(catRes.Body.Bytes(), []byte("entitlementId")) || bytes.Contains(catRes.Body.Bytes(), []byte(`"grants"`)) {
		t.Fatalf("catalog leaked server-only grant/entitlement fields: %s", catRes.Body.String())
	}
	if !bytes.Contains(catRes.Body.Bytes(), []byte("ios.no_ads")) || !bytes.Contains(catRes.Body.Bytes(), []byte("mega_bundle")) {
		t.Fatalf("catalog missing expected SKUs/products: %s", catRes.Body.String())
	}

	scope := "com.studio.ultra__app__v2_player"
	tok := issueToken(t, r, scope)

	// 2. Anti-SKU-substitution guard + real paid EUR currency/amount persistence
	st.SetReceiptVerifier(func(storeID, productID, receiptToken string) (store.ReceiptVerificationResult, error) {
		if receiptToken == "forged_cheap_sku" {
			return store.ReceiptVerificationResult{VerifiedStoreSku: "ios.cheap_099", PaidAmount: 0.99, Currency: "USD"}, nil
		}
		return store.ReceiptVerificationResult{VerifiedStoreSku: "ios.mega", PaidAmount: 10.99, Currency: "EUR"}, nil
	})

	subAttempt := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tok, map[string]any{
		"storeId": "apple", "productId": "mega_bundle", "receiptToken": "forged_cheap_sku",
	})
	if subAttempt.Code != http.StatusForbidden {
		t.Fatalf("SKU substitution MUST return 403, got %d %s", subAttempt.Code, subAttempt.Body.String())
	}

	okBundle := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tok, map[string]any{
		"storeId": "apple", "productId": "mega_bundle", "receiptToken": "real_mega_rcpt",
	})
	if okBundle.Code != http.StatusOK {
		t.Fatalf("valid mega_bundle verify failed: %d %s", okBundle.Code, okBundle.Body.String())
	}
	var bundleOrd store.OrderRecord
	_ = json.Unmarshal(okBundle.Body.Bytes(), &bundleOrd)
	if len(bundleOrd.Grants) != 2 || bundleOrd.Currency != "EUR" || bundleOrd.PriceUsd != 10.99 {
		t.Fatalf("expected 2 grants + real EUR 10.99, got %+v", bundleOrd)
	}
	if st.GetWalletBalance(scope, "gems") != 500 || st.GetWalletBalance(scope, "coins") != 5000 {
		t.Fatalf("multi-item wallet credit failed: gems=%d coins=%d", st.GetWalletBalance(scope, "gems"), st.GetWalletBalance(scope, "coins"))
	}

	// Refund multi-item bundle -> claws back BOTH Paid items & exposes revocation in /v1/monetization/state
	refBundle := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{
		"orderId": bundleOrd.OrderID, "revocationId": "rev_bundle_1",
	}, [2]string{"X-Webhook-Secret", "v2_secret"})
	if refBundle.Code != http.StatusOK || st.GetWalletBalance(scope, "gems") != 0 || st.GetWalletBalance(scope, "coins") != 0 {
		t.Fatalf("multi-item refund clawback failed: code=%d gems=%d coins=%d", refBundle.Code, st.GetWalletBalance(scope, "gems"), st.GetWalletBalance(scope, "coins"))
	}
	stateRes := doJSON(t, r, "GET", "/v1/monetization/state", tok, nil)
	if stateRes.Code != http.StatusOK || !bytes.Contains(stateRes.Body.Bytes(), []byte("rev_bundle_1")) {
		t.Fatalf("GET /v1/monetization/state missing rev_bundle_1: %d %s", stateRes.Code, stateRes.Body.String())
	}

	// 3. Family B Idempotency-Key deduplication + NonConsumable already_owned 409 guard
	pre1 := doJSON(t, r, "POST", "/v1/iap/precreate", tok, map[string]any{
		"storeId": "wechat_midas", "productId": "no_ads_pack",
	}, [2]string{"Idempotency-Key", "idem_noads_1"})
	pre2 := doJSON(t, r, "POST", "/v1/iap/precreate", tok, map[string]any{
		"storeId": "wechat_midas", "productId": "no_ads_pack",
	}, [2]string{"Idempotency-Key", "idem_noads_1"})
	var o1, o2 store.OrderRecord
	_ = json.Unmarshal(pre1.Body.Bytes(), &o1)
	_ = json.Unmarshal(pre2.Body.Bytes(), &o2)
	if pre1.Code != http.StatusOK || pre2.Code != http.StatusOK || o1.OrderID != o2.OrderID {
		t.Fatalf("Idempotency-Key failed to deduplicate precreate: %s vs %s", o1.OrderID, o2.OrderID)
	}
	pushRes := doJSON(t, r, "POST", "/v1/iap/webhook/push", "", map[string]any{"orderId": o1.OrderID}, [2]string{"X-Webhook-Secret", "v2_secret"})
	if pushRes.Code != http.StatusOK {
		t.Fatalf("push failed: %d", pushRes.Code)
	}
	dupNonConsumable := doJSON(t, r, "POST", "/v1/iap/precreate", tok, map[string]any{
		"storeId": "wechat_midas", "productId": "no_ads_pack",
	}, [2]string{"Idempotency-Key", "idem_noads_2"})
	if dupNonConsumable.Code != http.StatusConflict || !bytes.Contains(dupNonConsumable.Body.Bytes(), []byte("already_owned")) {
		t.Fatalf("NonConsumable duplicate precreate must return 409 already_owned, got %d %s", dupNonConsumable.Code, dupNonConsumable.Body.String())
	}

	// 4. Authoritative remote reward fulfillment (/v1/monetization/rewards/fulfill): idempotent + cross-owner 409 + SSV verifier
	rew1 := doJSON(t, r, "POST", "/v1/monetization/rewards/fulfill", tok, map[string]any{
		"operationId": "rv:ssv_1",
		"source":      "rewarded_ad:revive",
		"grants":      []map[string]any{{"itemId": "vip_gems", "amount": 25, "origin": "Free", "authority": "Authoritative"}},
	})
	rew2 := doJSON(t, r, "POST", "/v1/monetization/rewards/fulfill", tok, map[string]any{
		"operationId": "rv:ssv_1",
		"source":      "rewarded_ad:revive",
		"grants":      []map[string]any{{"itemId": "vip_gems", "amount": 25, "origin": "Free", "authority": "Authoritative"}},
	})
	if rew1.Code != http.StatusOK || !bytes.Contains(rew1.Body.Bytes(), []byte(`"newlyGranted":true`)) {
		t.Fatalf("authoritative reward grant failed: %d %s", rew1.Code, rew1.Body.String())
	}
	if rew2.Code != http.StatusOK || !bytes.Contains(rew2.Body.Bytes(), []byte(`"newlyGranted":false`)) || st.GetWalletBalance(scope, "vip_gems") != 25 {
		t.Fatalf("authoritative reward replay was not idempotent: %d %s wallet=%d", rew2.Code, rew2.Body.String(), st.GetWalletBalance(scope, "vip_gems"))
	}
	otherTok := issueToken(t, r, "com.studio.ultra__app__other")
	hijackRew := doJSON(t, r, "POST", "/v1/monetization/rewards/fulfill", otherTok, map[string]any{
		"operationId": "rv:ssv_1",
		"source":      "rewarded_ad:revive",
		"grants":      []map[string]any{{"itemId": "vip_gems", "amount": 25}},
	})
	if hijackRew.Code != http.StatusConflict {
		t.Fatalf("cross-owner operationId replay MUST return 409, got %d", hijackRew.Code)
	}
}
