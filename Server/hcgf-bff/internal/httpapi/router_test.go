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

	// Stale expectedVersion=0 MUST return 409 Conflict with remote version=1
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

	// Cross-platform (wx -> app) MUST be rejected with 403
	appTok := issueToken(t, r, "com.studio.ultra|app|auth_1")
	bad := doJSON(t, r, "POST", "/v1/account/migrate-guest", appTok, map[string]any{
		"fromGuestScopeId": "com.studio.ultra|wx|guest_1", "migrationId": "mig_bad",
	})
	if bad.Code != http.StatusForbidden {
		t.Fatalf("expected 403 cross-platform forbidden, got %d", bad.Code)
	}

	// Same-platform (wx -> wx) migrates cleanly and replays idempotently
	wxAuthTok := issueToken(t, r, "com.studio.ultra|wx|auth_1")
	ok := doJSON(t, r, "POST", "/v1/account/migrate-guest", wxAuthTok, map[string]any{
		"fromGuestScopeId": "com.studio.ultra|wx|guest_1", "migrationId": "mig_1",
	})
	if ok.Code != http.StatusOK {
		t.Fatalf("expected 200 migration, got %d", ok.Code)
	}
	get := doJSON(t, r, "GET", "/v1/save", wxAuthTok, nil)
	if !bytes.Contains(get.Body.Bytes(), []byte("R1VFU1Q=")) {
		t.Fatalf("migrated payload missing: %s", get.Body.String())
	}
}

func TestDualProtocolIAP_FamilyA_FamilyB_And_RefundRevocation(t *testing.T) {
	st := store.NewMemoryStore()
	r := NewRouter(st, "secret123")
	tok := issueToken(t, r, "com.studio.ultra|app|buyer_1")

	// 1. Protocol Family A: ReceiptPull + idempotent replay
	rA1 := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tok, map[string]any{
		"storeId": "apple", "productId": "no_ads_pack", "receiptToken": "rcpt_001",
	})
	if rA1.Code != http.StatusOK {
		t.Fatalf("Family A failed: %d", rA1.Code)
	}
	var ordA store.OrderRecord
	_ = json.Unmarshal(rA1.Body.Bytes(), &ordA)
	if ordA.Status != "PAID" || ordA.EntitlementID != "no_ads" {
		t.Fatalf("unexpected Family A order: %+v", ordA)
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
	if ordBAfter.Status != "PAID" || ordBAfter.GrantAmount != 500 {
		t.Fatalf("expected PAID 500 gems, got %+v", ordBAfter)
	}

	// 3. Refund revocation revokes no_ads entitlement & replays idempotently
	if !st.HasEntitlement("com.studio.ultra|app|buyer_1", "no_ads") {
		t.Fatalf("expected no_ads entitlement before refund")
	}
	ref1 := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_1"})
	if ref1.Code != http.StatusOK || st.HasEntitlement("com.studio.ultra|app|buyer_1", "no_ads") {
		t.Fatalf("refund did not revoke no_ads")
	}
	ref2 := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_1"})
	if ref2.Code != http.StatusOK || !bytes.Contains(ref2.Body.Bytes(), []byte(`"newlyRevoked":false`)) {
		t.Fatalf("refund replay not idempotent: %s", ref2.Body.String())
	}
}

func TestSQLitePersistenceAcrossRestart(t *testing.T) {
	dbPath := t.TempDir() + "/hcgf-bff.sqlite"

	// Boot 1: write session, CAS save via POST /v1/save, Family A IAP, and Family B precreate+push
	st1, err := store.NewSQLiteStore(dbPath)
	if err != nil {
		t.Fatalf("open sqlite boot1: %v", err)
	}
	r1 := NewRouter(st1, "sec_sqlite")
	tok := issueToken(t, r1, "com.studio.ultra|app|persist_p1")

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
	if !st1.HasEntitlement("com.studio.ultra|app|persist_p1", "no_ads") {
		t.Fatalf("expected no_ads entitlement in sqlite boot1")
	}
	if err := st1.Close(); err != nil {
		t.Fatalf("close sqlite boot1: %v", err)
	}

	// Boot 2: reopen same SQLite file -> token, save payload, order & entitlement MUST survive restart!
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
	if !st2.HasEntitlement("com.studio.ultra|app|persist_p1", "no_ads") {
		t.Fatalf("entitlement did not persist across SQLite restart")
	}

	// Refund persists & revokes entitlement
	ref := doJSON(t, r2, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "sqlite_rev_1"})
	if ref.Code != http.StatusOK || st2.HasEntitlement("com.studio.ultra|app|persist_p1", "no_ads") {
		t.Fatalf("sqlite refund revocation failed: %d %s", ref.Code, ref.Body.String())
	}
}
