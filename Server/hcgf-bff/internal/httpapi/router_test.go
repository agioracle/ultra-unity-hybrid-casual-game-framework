package httpapi

import (
	"bytes"
	"database/sql"
	"encoding/json"
	"math"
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

func TestSaveAuthorityUnconfigured(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	r := NewRouter(st, "sec")
	const scope = "com.studio.ultra|app|p1"
	tok := issueToken(t, r, scope)
	data := map[string]any{"expectedVersion": 0, "payloadBase64": "AQID"}
	for _, method := range []string{"POST", "PUT"} {
		for _, proof := range []string{"not-issued", ""} {
			res := doJSON(t, r, method, "/v1/save", tok, data, [2]string{"X-Server-Authority-Token", proof})
			if res.Code != http.StatusForbidden {
				t.Errorf("%s without verifier returned %d", method, res.Code)
			}
		}
		res := doJSON(t, r, method, "/v1/save?bucket=%20CommercialLedger%20", tok, data)
		if res.Code != http.StatusForbidden {
			t.Errorf("%s ledger returned %d", method, res.Code)
		}
	}
	for _, bucket := range []string{"HotProgress", "CommercialLedger"} {
		if _, found, err := st.GetSaveBucket(scope, bucket); found || err != nil {
			t.Errorf("unexpected %s state: found=%t err=%v", bucket, found, err)
		}
	}
}

func TestSaveAuthorityBoundWrite(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	const scope = "com.studio.ultra|app|p1"
	r := NewRouterWithConfig(st, RouterConfig{
		AllowInsecureDevAuth: true,
		SaveAuthorityVerifier: func(owner, bucket string, version int64, payload, proof string) error {
			if owner == scope && bucket == "ColdArchive" && version == 0 && payload == "AQID" && proof == "fixture" {
				return nil
			}
			return store.ErrVerificationFailed
		},
	})
	tok := issueToken(t, r, scope)
	other := issueToken(t, r, "com.studio.ultra|app|p2")
	const header = "X-Server-Authority-Token"
	for _, tc := range []struct {
		method, owner, bucket, payload, proof string
		version                               int
		want                                  int
	}{
		{"POST", tok, "ColdArchive", "AQID", "", 0, 403},
		{"PUT", tok, "ColdArchive", "AQID", "wrong", 0, 403},
		{"POST", other, "ColdArchive", "AQID", "fixture", 0, 403},
		{"PUT", tok, "HotProgress", "AQID", "fixture", 0, 403},
		{"POST", tok, "ColdArchive", "BAUG", "fixture", 0, 403},
		{"PUT", tok, "ColdArchive", "AQID", "fixture", 1, 403},
		{"POST", tok, "ColdArchive", "AQID", "fixture", 0, 200},
		{"PUT", tok, "ColdArchive", "AQID", "fixture", 0, 409},
		{"POST", tok, "ColdArchive", "AQID", "", 1, 403},
	} {
		var headers [][2]string
		if tc.proof != "" {
			headers = append(headers, [2]string{header, tc.proof})
		}
		data := map[string]any{"bucket": tc.bucket, "expectedVersion": tc.version, "payloadBase64": tc.payload}
		res := doJSON(t, r, tc.method, "/v1/save", tc.owner, data, headers...)
		if res.Code != tc.want {
			t.Errorf("%s %s version %d: got %d want %d", tc.method, tc.bucket, tc.version, res.Code, tc.want)
		}
	}
	rec, found, err := st.GetSaveBucket(scope, "ColdArchive")
	if err != nil || !found || rec.Version != 1 || rec.PayloadBase64 != "AQID" {
		t.Fatalf("unexpected archive: %+v found=%t err=%v", rec, found, err)
	}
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
	stale := doJSON(t, r, "PUT", "/v1/save", guestTok, map[string]any{"expectedVersion": 0, "payloadBase64": "AQ=="})
	if stale.Code != http.StatusConflict || !bytes.Contains(stale.Body.Bytes(), []byte("guest_already_migrated")) {
		t.Errorf("retired guest write: %d %s", stale.Code, stale.Body.String())
	}
	reverse := doJSON(t, r, "POST", "/v1/account/migrate-guest", guestTok, map[string]any{
		"fromGuestScopeId": "com.studio.ultra|wx|auth_1", "fromGuestToken": wxAuthTok, "migrationId": "reverse",
	})
	if reverse.Code != http.StatusConflict {
		t.Errorf("migration into retired guest: %d", reverse.Code)
	}
	get := doJSON(t, r, "GET", "/v1/save", wxAuthTok, nil)
	if !bytes.Contains(get.Body.Bytes(), []byte("R1VFU1Q=")) {
		t.Fatalf("migrated payload missing: %s", get.Body.String())
	}

	for _, target := range []struct {
		scope string
		code  int
	}{
		{"com.studio.ultra|wx|auth_1", http.StatusOK},
		{"com.studio.ultra|wx|auth_2", http.StatusConflict},
	} {
		replay := doJSON(t, r, "POST", "/v1/account/migrate-guest", issueToken(t, r, target.scope), map[string]any{
			"fromGuestScopeId": "com.studio.ultra|wx|guest_1", "fromGuestToken": guestTok, "migrationId": "mig_1",
		})
		if replay.Code != target.code {
			t.Fatalf("migration replay %s got %d want %d", target.scope, replay.Code, target.code)
		}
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

func TestGuestMigrationDuringVerificationPreventsLateWrites(t *testing.T) {
	for _, reward := range []bool{false, true} {
		path := t.TempDir() + "/move.db"
		st, err := store.NewSQLiteStore(path)
		if err != nil {
			t.Fatal(err)
		}
		other, err := store.NewSQLiteStore(path)
		if err != nil {
			t.Fatal(err)
		}
		const guest = "game__wx__old"
		const member = "game__wx__new"
		migrate := func() error { return other.MigrateGuest(guest, member, "mid-flight") }
		if reward {
			st.SetRewardVerifier(func(_, _, _, _ string, _ []store.RewardGrant) error { return migrate() })
			_, _, err = st.FulfillAuthoritativeReward(guest, "reward", "source", "", []store.RewardGrant{{ItemID: "gems", Amount: 7}})
		} else {
			st.SetReceiptVerifier(func(_, _, _ string) (store.ReceiptVerificationResult, error) {
				return store.ReceiptVerificationResult{}, migrate()
			})
			_, err = st.VerifyReceiptFamilyA(guest, "apple", "new", "gems_500", "receipt")
		}
		_, guestBalErr := st.GetWalletBalance(guest, "gems")
		if err != store.ErrGuestMigrated || guestBalErr != store.ErrGuestMigrated || balanceOf(t, st, member, "gems") != 0 {
			t.Errorf("reward=%v: late verification got %v guestBalErr=%v", reward, err, guestBalErr)
		}
		other.Close()
		st.Close()
	}
}

func TestGuestMigrationRetiresCommercialWritesAndPreservesLatePush(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	r := NewRouter(st, "sec")
	const guest = "game__wx__guest"
	const member = "game__wx__member"
	old := issueToken(t, r, guest)
	current := issueToken(t, r, member)
	pre := map[string]any{"storeId": "wechat_midas", "productId": "gems_500", "idempotencyKey": "before"}
	res := doJSON(t, r, "POST", "/v1/iap/precreate", old, pre)
	var order store.OrderRecord
	if res.Code != 200 || json.Unmarshal(res.Body.Bytes(), &order) != nil || order.Status != "PENDING" {
		t.Fatal("missing pending order")
	}
	move := map[string]any{"fromGuestScopeId": guest, "fromGuestToken": old, "migrationId": "move"}
	migrate := func() {
		t.Helper()
		if got := doJSON(t, r, "POST", "/v1/account/migrate-guest", current, move); got.Code != 200 {
			t.Fatalf("move failed: %d", got.Code)
		}
	}
	migrate()
	if poll := doJSON(t, r, "GET", "/v1/iap/orders/"+order.OrderID, old, nil); poll.Code != 409 || !bytes.Contains(poll.Body.Bytes(), []byte("guest_already_migrated")) {
		t.Errorf("retired guest poll got %d", poll.Code)
	}
	checks := 0
	st.SetReceiptVerifier(func(_, _, _ string) (store.ReceiptVerificationResult, error) {
		checks++
		return store.ReceiptVerificationResult{}, nil
	})
	st.SetRewardVerifier(func(_, _, _, _ string, _ []store.RewardGrant) error { checks++; return nil })
	for _, tc := range []struct {
		path string
		body map[string]any
	}{
		{"/v1/iap/verify-receipt", map[string]any{"storeId": "apple", "productId": "gems_500", "receiptToken": "after", "clientOrderId": "new"}},
		{"/v1/iap/precreate", map[string]any{"storeId": "wechat_midas", "productId": "gems_500", "idempotencyKey": "after"}},
		{"/v1/monetization/rewards/fulfill", map[string]any{"operationId": "after", "source": "test", "grants": []store.RewardGrant{{ItemID: "gems", Amount: 7}}}},
	} {
		got := doJSON(t, r, "POST", tc.path, old, tc.body)
		if got.Code != 409 || !bytes.Contains(got.Body.Bytes(), []byte("guest_already_migrated")) {
			t.Errorf("%s: retired guest got %d, expected guest_already_migrated", tc.path, got.Code)
		}
	}
	for _, readPath := range []string{"/v1/save", "/v1/wallet/gems", "/v1/account/entitlements", "/v1/monetization/state"} {
		got := doJSON(t, r, "GET", readPath, old, nil)
		if got.Code != 409 || !bytes.Contains(got.Body.Bytes(), []byte("guest_already_migrated")) {
			t.Errorf("GET %s: retired guest got %d %s, expected 409 guest_already_migrated", readPath, got.Code, got.Body.String())
		}
	}
	if _, guestErr := st.GetWalletBalance(guest, "gems"); checks != 0 || guestErr != store.ErrGuestMigrated {
		t.Errorf("retired guest reached %d verifiers or unexpected err=%v", checks, guestErr)
	}
	for i := 0; i < 2; i++ {
		paid, err := st.ConfirmOrderPushFamilyB(order.OrderID)
		if err != nil || paid.ScopeID != member || paid.Status != "PAID" {
			t.Fatalf("late push failed: %v", err)
		}
		migrate()
	}
	if _, guestErr := st.GetWalletBalance(guest, "gems"); balanceOf(t, st, member, "gems") != 500 || guestErr != store.ErrGuestMigrated {
		t.Error("late push did not settle exactly once to member")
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
	if _, guestErr := st.GetWalletBalance(guestScope, "gems"); balanceOf(t, st, wxAuthScope, "gems") != 100 || guestErr != store.ErrGuestMigrated {
		t.Fatalf("wallet balance did not transfer cleanly (guestErr=%v)", guestErr)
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
	if balanceOf(t, st, scope, "gems") != 100 {
		t.Fatalf("expected 100 gems in authoritative wallet, got %d", balanceOf(t, st, scope, "gems"))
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
	if ordBAfter.Status != "PAID" || ordBAfter.GrantAmount != 500 || balanceOf(t, st, scope, "gems") != 600 {
		t.Fatalf("expected PAID 500 gems (total 600), got %+v wallet=%d", ordBAfter, balanceOf(t, st, scope, "gems"))
	}

	// 3. Refund revocation requires webhook/admin secret, revokes entitlement + claws back wallet & replays idempotently
	unauthRef := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_unauth"})
	if unauthRef.Code != http.StatusForbidden {
		t.Fatalf("refund without webhook secret MUST return 403, got %d", unauthRef.Code)
	}
	ref1 := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_1"}, [2]string{"X-Webhook-Secret", "secret123"})
	if ref1.Code != http.StatusOK || st.HasEntitlement(scope, "no_ads") || balanceOf(t, st, scope, "gems") != 500 {
		t.Fatalf("refund did not revoke no_ads or clawback 100 gems (wallet=%d)", balanceOf(t, st, scope, "gems"))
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
	if !st1.HasEntitlement(scope, "no_ads") || balanceOf(t, st1, scope, "gems") != 100 {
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
	if !st2.HasEntitlement(scope, "no_ads") || balanceOf(t, st2, scope, "gems") != 100 {
		t.Fatalf("entitlement/wallet did not persist across SQLite restart")
	}

	// Refund persists, revokes entitlement, and claws back wallet gems
	ref := doJSON(t, r2, "POST", "/v1/iap/refund", tok, map[string]any{"orderId": ordA.OrderID, "revocationId": "sqlite_rev_1"}, [2]string{"X-Webhook-Secret", "sec_sqlite"})
	if ref.Code != http.StatusOK || st2.HasEntitlement(scope, "no_ads") || balanceOf(t, st2, scope, "gems") != 0 {
		t.Fatalf("sqlite refund revocation/clawback failed: %d %s wallet=%d", ref.Code, ref.Body.String(), balanceOf(t, st2, scope, "gems"))
	}
}

func TestSecurityHardening_FailClosedWebhook_CrossAccountReplay_RefundStateMachine_And_MigrationGuards(t *testing.T) {
	st := store.NewMemoryStore()
	defer func() { _ = st.Close() }()

	// 1. Empty webhook secret MUST fail closed (403)
	strict := store.NewMemoryStore()
	defer strict.Close()
	rNoSecret := NewRouterWithConfig(strict, RouterConfig{WebhookSecret: "", AllowInsecureDevAuth: false})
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
	if refPend.Code != http.StatusOK || balanceOf(t, st, "com.studio.g1__app__playerA", "gems") != 100 {
		t.Fatalf("refunding PENDING order must NOT claw back existing 100 gems, wallet=%d", balanceOf(t, st, "com.studio.g1__app__playerA", "gems"))
	}

	if events := revocationsOf(t, st, "com.studio.g1__app__playerA"); len(events) != 1 || len(events[0].LocalPaid) != 0 {
		t.Fatalf("cancelled order must never instruct local debit: %+v", events)
	}

	// Give playerA another paid order (500 gems -> total 600), then refund ordA TWICE with DIFFERENT revocationIds -> must deduct 100 only ONCE (500 left)!
	_ = doJSON(t, r, "POST", "/v1/iap/verify-receipt", tokA, map[string]any{"storeId": "apple", "productId": "gems_500", "receiptToken": "rcpt_500"})
	_ = doJSON(t, r, "POST", "/v1/iap/refund", tokA, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_first"}, [2]string{"X-Webhook-Secret", "prod_secret"})
	_ = doJSON(t, r, "POST", "/v1/iap/refund", tokA, map[string]any{"orderId": ordA.OrderID, "revocationId": "rev_second_different_id"}, [2]string{"X-Webhook-Secret", "prod_secret"})
	if bal := balanceOf(t, st, "com.studio.g1__app__playerA", "gems"); bal != 500 {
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
	if timeRes.Header().Get("Cache-Control") != "no-store" {
		t.Fatal("clock responses must not be cached")
	}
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
	reused := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tok, map[string]any{
		"storeId": "apple", "productId": "no_ads_pack", "receiptToken": "real_mega_rcpt",
	})
	if reused.Code != http.StatusForbidden {
		t.Fatalf("same receipt cannot identify a different product: %d", reused.Code)
	}
	var bundleOrd store.OrderRecord
	_ = json.Unmarshal(okBundle.Body.Bytes(), &bundleOrd)
	if len(bundleOrd.Grants) != 2 || bundleOrd.Currency != "EUR" || bundleOrd.PriceUsd != 10.99 {
		t.Fatalf("expected 2 grants + real EUR 10.99, got %+v", bundleOrd)
	}
	if balanceOf(t, st, scope, "gems") != 500 || balanceOf(t, st, scope, "coins") != 5000 {
		t.Fatalf("multi-item wallet credit failed: gems=%d coins=%d", balanceOf(t, st, scope, "gems"), balanceOf(t, st, scope, "coins"))
	}

	// Refund multi-item bundle -> claws back BOTH Paid items & exposes revocation in /v1/monetization/state
	refBundle := doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]any{
		"orderId": bundleOrd.OrderID, "revocationId": "rev_bundle_1",
	}, [2]string{"X-Webhook-Secret", "v2_secret"})
	if refBundle.Code != http.StatusOK || balanceOf(t, st, scope, "gems") != 0 || balanceOf(t, st, scope, "coins") != 0 {
		t.Fatalf("multi-item refund clawback failed: code=%d gems=%d coins=%d", refBundle.Code, balanceOf(t, st, scope, "gems"), balanceOf(t, st, scope, "coins"))
	}
	stateRes := doJSON(t, r, "GET", "/v1/monetization/state", tok, nil)
	var state struct {
		Revocations []struct {
			LocalPaid []store.RewardGrant `json:"localPaid"`
		} `json:"revocations"`
	}
	if err := json.Unmarshal(stateRes.Body.Bytes(), &state); err != nil || len(state.Revocations) != 1 ||
		len(state.Revocations[0].LocalPaid) != 2 || state.Revocations[0].LocalPaid[0] != bundleOrd.Grants[0] ||
		state.Revocations[0].LocalPaid[1] != bundleOrd.Grants[1] {
		t.Fatalf("missing frozen local paid bundle: %s", stateRes.Body.String())
	}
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
	for _, request := range []map[string]any{
		{"storeId": "douyin_pay", "productId": "no_ads_pack"},
		{"storeId": "wechat_midas", "productId": "mega_bundle"},
	} {
		wrong := doJSON(t, r, "POST", "/v1/iap/precreate", tok, request, [2]string{"Idempotency-Key", "idem_noads_1"})
		if wrong.Code != http.StatusForbidden {
			t.Fatalf("precreate key changed store or product: %d", wrong.Code)
		}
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
	if rew2.Code != http.StatusOK || !bytes.Contains(rew2.Body.Bytes(), []byte(`"newlyGranted":false`)) || balanceOf(t, st, scope, "vip_gems") != 25 {
		t.Fatalf("authoritative reward replay was not idempotent: %d %s wallet=%d", rew2.Code, rew2.Body.String(), balanceOf(t, st, scope, "vip_gems"))
	}
	for _, changed := range []struct {
		source, item, origin string
		amount               int
	}{
		{"rewarded_ad:other", "vip_gems", "Free", 25},
		{"rewarded_ad:revive", "vip_gems", "Free", 26},
		{"rewarded_ad:revive", "vip_gems", "Paid", 25},
		{"rewarded_ad:revive", "coins", "Free", 25},
	} {
		res := doJSON(t, r, "POST", "/v1/monetization/rewards/fulfill", tok, map[string]any{
			"operationId": "rv:ssv_1",
			"source":      changed.source,
			"grants":      []map[string]any{{"itemId": changed.item, "amount": changed.amount, "origin": changed.origin}},
		})
		if res.Code != http.StatusConflict || balanceOf(t, st, scope, "vip_gems") != 25 {
			t.Fatalf("changed reward %+v got %d, expected 409 and unchanged balance", changed, res.Code)
		}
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

func TestReceiptBoundToFirstClientOrder(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	r := NewRouter(st, "")
	token := issueToken(t, r, "com.studio.orders__memory__alpha")
	verify := func(clientID string) *httptest.ResponseRecorder {
		return doJSON(t, r, "POST", "/v1/iap/verify-receipt", token, map[string]any{
			"storeId": "apple", "clientOrderId": clientID, "productId": "gems_500", "receiptToken": "sample-only-receipt",
		})
	}
	first := verify("client-a")
	var order store.OrderRecord
	if first.Code != http.StatusOK || json.Unmarshal(first.Body.Bytes(), &order) != nil || order.OrderID == "" {
		t.Fatal("first checkout failed")
	}
	secondReceipt := doJSON(t, r, "POST", "/v1/iap/verify-receipt", token, map[string]any{
		"storeId": "apple", "clientOrderId": "client-a", "productId": "gems_500", "receiptToken": "another-receipt",
	})
	if secondReceipt.Code != http.StatusConflict || balanceOf(t, st, order.ScopeID, "gems") != 500 {
		t.Fatalf("duplicate client fulfillment key must not mint another order: %d", secondReceipt.Code)
	}
	replay := verify("client-a")
	if replay.Code != http.StatusOK || !bytes.Equal(first.Body.Bytes(), replay.Body.Bytes()) {
		t.Error("same intent must return the same order")
	}
	for _, alias := range []string{"client-b", ""} {
		if got := verify(alias).Code; got != http.StatusConflict {
			t.Errorf("receipt reused with another local fulfillment key: HTTP %d", got)
		}
	}
	poll := doJSON(t, r, "GET", "/v1/iap/orders/"+order.OrderID, token, nil)
	if poll.Code != http.StatusOK || bytes.Contains(first.Body.Bytes(), []byte("receiptToken")) || bytes.Contains(poll.Body.Bytes(), []byte("sample-only-receipt")) {
		t.Error("receipt must not appear in client order responses")
	}
}

func TestDevMeteorConfig(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	const path = "/v1/dev/meteor"
	strict := store.NewMemoryStore()
	defer strict.Close()
	prod := NewRouterWithConfig(strict, RouterConfig{DevMeteorInterval: 5})
	if got := doJSON(t, prod, "GET", path, "", nil); got.Code != http.StatusNotFound {
		t.Fatal("production exposed development configuration")
	}
	dev := NewRouterWithConfig(st, RouterConfig{AllowInsecureDevAuth: true, DevMeteorInterval: 5})
	if got := doJSON(t, dev, "GET", path, "", nil); got.Code != http.StatusUnauthorized {
		t.Fatal("missing authentication")
	}
	for _, scope := range []string{"orbit_a", "orbit_b"} {
		token := issueToken(t, dev, scope)
		if got := doJSON(t, dev, "GET", path+"?fault=503", token, nil); got.Code != http.StatusServiceUnavailable {
			t.Fatal("failure probe did not fail")
		}
		got := doJSON(t, dev, "GET", path+"?scopeId=other", token, nil)
		var result struct {
			ScopeID  string `json:"scopeId"`
			Interval int    `json:"interval"`
		}
		if got.Code != http.StatusOK || got.Header().Get("Cache-Control") != "no-store" ||
			json.Unmarshal(got.Body.Bytes(), &result) != nil || result.ScopeID != scope || result.Interval != 5 {
			t.Fatalf("wrong player or configuration: %s", got.Body.String())
		}
	}
}

func TestRefundIdentityAndRepurchase(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	st.BindRouterMode(true)
	const scope = "com.studio.orders__memory__owner"
	buy := func(id string) string {
		order, err := st.VerifyReceiptFamilyA(scope, "apple", id, "no_ads_pack", "test_"+id)
		if err != nil {
			t.Fatal(err)
		}
		return order.OrderID
	}
	first, second := buy("local_one"), buy("local_two")
	if ok, err := st.ProcessRefund(scope, first, "refund:one"); !ok || err != nil {
		t.Fatalf("first refund: %v %v", ok, err)
	}
	if _, err := st.ProcessRefund(scope, second, "refund:one"); err != store.ErrOperationConflict {
		t.Errorf("same event, different order must conflict, got %v", err)
	}
	if _, err := st.ProcessRefund("other", first, "refund:one"); err != store.ErrOperationConflict {
		t.Errorf("wrong owner accepted: %v", err)
	}
	if ok, err := st.ProcessRefund(scope, first, "refund:alias"); ok || err != nil {
		t.Fatalf("alias: %v %v", ok, err)
	}
	rows := revocationsOf(t, st, scope)
	body, _ := json.Marshal(rows)
	if len(rows) != 1 || rows[0].EntitlementID != "" || !bytes.Contains(body, []byte(`"clientOrderId":"local_one"`)) {
		t.Fatalf("alias must not revoke a second paid grant, got %s", body)
	}
	if _, err := st.ProcessRefund(scope, second, "refund:two"); err != nil {
		t.Fatal(err)
	}
	rows = revocationsOf(t, st, scope)
	if len(rows) != 2 || rows[1].EntitlementID != "no_ads" || balanceOf(t, st, scope, "gems") != 0 {
		t.Fatalf("last paid order should revoke once: %+v", rows)
	}
}

func TestRefundUsesOriginalPaidLocalItems(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	st.BindRouterMode(true)
	const scope = "com.studio.orders__memory__filter"
	product := store.ProductCatalogItem{ProductID: "pack", StoreSkus: map[string]string{"apple": "test.pack"}, Grants: []store.RewardGrant{
		{ItemID: "coins", Origin: "Paid", Authority: "Local", Amount: 30},
		{ItemID: "bonus", Origin: "Free", Authority: "Local", Amount: 20},
		{ItemID: "vip", Origin: "Paid", Authority: "Authoritative", Amount: 10},
	}}
	if err := st.SetCatalog([]store.ProductCatalogItem{product}); err != nil {
		t.Fatal(err)
	}
	order, err := st.VerifyReceiptFamilyA(scope, "apple", "original", "pack", "mock_original")
	if err != nil {
		t.Fatal(err)
	}
	product.Grants[0].Amount = 900
	if err := st.SetCatalog([]store.ProductCatalogItem{product}); err != nil {
		t.Fatal(err)
	}
	if _, err := st.ProcessRefund(scope, order.OrderID, "refund:original"); err != nil {
		t.Fatal(err)
	}
	rows := revocationsOf(t, st, scope)
	if len(rows) != 1 || len(rows[0].LocalPaid) != 1 || rows[0].LocalPaid[0].ItemID != "coins" || rows[0].LocalPaid[0].Amount != 30 {
		t.Fatalf("refund must use original paid local grant only: %+v", rows)
	}
}

func TestWalletOverflowRollsBackWholeRewardAndMigration(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	r := NewRouter(st, "sec")
	const owner = "com.studio.ultra|wx|auth_limit"
	const guest = "com.studio.ultra|wx|guest_limit"
	token := issueToken(t, r, owner)
	guestToken := issueToken(t, r, guest)
	grant := func(tok, id string, amount int64) int {
		return doJSON(t, r, "POST", "/v1/monetization/rewards/fulfill", tok, map[string]any{
			"source": "lab", "operationId": id, "grants": []store.RewardGrant{{ItemID: "coins", Amount: 1}, {ItemID: "gems", Amount: amount}},
		}).Code
	}
	if grant(token, "max", math.MaxInt64-1) != 200 || grant(guestToken, "guest", 2) != 200 {
		t.Fatal("seed")
	}
	if code := grant(token, "retry", 2); code != 409 {
		t.Fatalf("overflow HTTP %d", code)
	}
	if grant(token, "retry", 1) != 200 {
		t.Fatal("rolled-back operation should be reusable")
	}
	migration := doJSON(t, r, "POST", "/v1/account/migrate-guest", token, map[string]string{
		"fromGuestScopeId": guest, "fromGuestToken": guestToken, "migrationId": "limit"})
	if migration.Code != 409 {
		t.Fatalf("migration HTTP %d", migration.Code)
	}
	for _, tc := range []struct {
		token, item string
		want        int64
	}{{token, "coins", 2}, {token, "gems", math.MaxInt64}, {guestToken, "coins", 1}, {guestToken, "gems", 2}} {
		res := doJSON(t, r, "GET", "/v1/wallet/"+tc.item, tc.token, nil)
		var got struct{ Balance int64 }
		if res.Code != 200 || json.Unmarshal(res.Body.Bytes(), &got) != nil || got.Balance != tc.want {
			t.Fatalf("wallet %s want %d got %s", tc.item, tc.want, res.Body.String())
		}
	}
}

func TestEmptyBucketConflictIncludesOwner(t *testing.T) {
	st, err := store.NewSQLiteStore(t.TempDir() + "/empty.db")
	if err != nil {
		t.Fatal(err)
	}
	defer st.Close()
	r := NewRouter(st, "sec")
	scope := "com.studio.ultra|wx|empty"
	tok := issueToken(t, r, scope)
	res := doJSON(t, r, "POST", "/v1/save", tok, map[string]any{
		"bucket": "ColdArchive", "expectedVersion": 2, "payloadBase64": "AQ==",
	})
	var conflict struct {
		Remote store.CloudSaveRecord `json:"remote"`
	}
	if res.Code != http.StatusConflict || json.Unmarshal(res.Body.Bytes(), &conflict) != nil ||
		conflict.Remote.ScopeID != scope || conflict.Remote.Bucket != "ColdArchive" || conflict.Remote.Version != 0 {
		t.Fatalf("empty conflict lacks scope or bucket: %s", res.Body.String())
	}
}

func TestStorageErrorsNeverReportEmptyWalletOrState(t *testing.T) {
	path := t.TempDir() + "/fault.db"
	st, err := store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	defer st.Close()
	r := NewRouter(st, "sec")
	tok := issueToken(t, r, "com.studio.ultra|wx|account")
	db, err := sql.Open("sqlite", path)
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	created := doJSON(t, r, "POST", "/v1/iap/precreate", tok, map[string]any{"storeId": "wechat_midas", "productId": "gems_500"})
	var pending store.OrderRecord
	if created.Code != 200 || json.Unmarshal(created.Body.Bytes(), &pending) != nil || pending.OrderID == "" {
		t.Fatal("order fixture failed")
	}
	for _, tc := range []struct{ table, path string }{{"iap_orders", "/v1/iap/orders/" + pending.OrderID}, {"cloud_saves_v2", "/v1/save?bucket=ColdArchive"}, {"wallets", "/v1/wallet/gems"}, {"revocations", "/v1/monetization/state"}, {"entitlements", "/v1/account/entitlements"}} {
		if _, err := db.Exec("ALTER TABLE " + tc.table + " RENAME TO offline"); err != nil {
			t.Fatal(err)
		}
		res := doJSON(t, r, "GET", tc.path, tok, nil)
		if res.Code != 503 || res.Body.String() != `{"error":"storage_unavailable"}` {
			t.Errorf("%s HTTP %d %s", tc.table, res.Code, res.Body.String())
		}
		if _, err := db.Exec("ALTER TABLE offline RENAME TO " + tc.table); err != nil {
			t.Fatal(err)
		}
		if recovered := doJSON(t, r, "GET", tc.path, tok, nil); recovered.Code != 200 {
			t.Fatal("failed to recover", tc.path)
		}
	}
}

func balanceOf(t *testing.T, st store.Repository, scope, item string) int64 {
	t.Helper()
	v, err := st.GetWalletBalance(scope, item)
	if err != nil {
		t.Fatal(err)
	}
	return v
}

func revocationsOf(t *testing.T, st store.Repository, scope string) []store.RevocationRecord {
	t.Helper()
	_, events, err := st.MonetizationState(scope)
	if err != nil {
		t.Fatal(err)
	}
	return events
}

func TestPrecreateReservation(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	r := NewRouter(st, "reservation-test")
	const scope = "com.studio.orders__memory__race"
	tok := issueToken(t, r, scope)
	pre := func(token, product, channel, key string) *httptest.ResponseRecorder {
		return doJSON(t, r, "POST", "/v1/iap/precreate", token, map[string]string{
			"storeId": channel, "productId": product,
		}, [2]string{"Idempotency-Key", key})
	}
	type attempt struct {
		channel  string
		response *httptest.ResponseRecorder
	}
	ch := make(chan attempt, 2)
	for _, channel := range []string{"wechat_midas", "douyin_pay"} {
		go func(id string) { ch <- attempt{id, pre(tok, "no_ads_pack", id, id)} }(channel)
	}
	win, lose := <-ch, <-ch
	if lose.response.Code == 200 {
		win, lose = lose, win
	}
	if win.response.Code != 200 || lose.response.Code != 409 || !bytes.Contains(lose.response.Body.Bytes(), []byte("order_pending")) {
		t.Fatalf("two devices: %d and %d, %s", win.response.Code, lose.response.Code, lose.response.Body.String())
	}
	var first store.OrderRecord
	if err := json.Unmarshal(win.response.Body.Bytes(), &first); err != nil || first.Status != "PENDING" || first.OrderID == "" {
		t.Fatal("missing reservation")
	}
	if again := pre(tok, "no_ads_pack", win.channel, win.channel); !bytes.Equal(again.Body.Bytes(), win.response.Body.Bytes()) {
		t.Fatal("lost retry")
	}
	if res := pre(tok, "no_ads_pack", win.channel, ""); res.Code != 409 {
		t.Fatal("unkeyed duplicate")
	}
	if res := pre(issueToken(t, r, scope+"_other"), "no_ads_pack", win.channel, win.channel); res.Code != 200 {
		t.Fatal("different owner blocked")
	}
	for _, key := range []string{"one", "two"} {
		if res := pre(tok, "gems_500", win.channel, key); res.Code != 200 {
			t.Fatal("consumable blocked")
		}
	}
	if ok, err := st.ProcessRefund(scope, first.OrderID, "cancel-one"); ok || err != nil {
		t.Fatalf("cancel: %v %v", ok, err)
	}
	if old, err := st.ConfirmOrderPushFamilyB(first.OrderID); err != nil || old.Status != "CANCELLED" || balanceOf(t, st, scope, "gems") != 0 {
		t.Fatal("cancelled order granted")
	}
	next := pre(tok, "no_ads_pack", lose.channel, lose.channel)
	var second store.OrderRecord
	if next.Code != 200 || json.Unmarshal(next.Body.Bytes(), &second) != nil || second.OrderID == first.OrderID {
		t.Fatal("cancel did not release")
	}
	for i := 0; i < 2; i++ {
		if _, err := st.ConfirmOrderPushFamilyB(second.OrderID); err != nil {
			t.Fatal(err)
		}
	}
	if res := pre(tok, "no_ads_pack", win.channel, "third"); res.Code != 409 || !bytes.Contains(res.Body.Bytes(), []byte("already_owned")) || balanceOf(t, st, scope, "gems") != 100 {
		t.Fatal("ownership check failed")
	}
	if _, err := st.ProcessRefund(scope, second.OrderID, "refund-two"); err != nil {
		t.Fatal(err)
	}
	if res := pre(tok, "no_ads_pack", win.channel, "third"); res.Code != 200 || balanceOf(t, st, scope, "gems") != 0 {
		t.Fatal("refund did not release")
	}
}

func TestPrecreateReservationRestart(t *testing.T) {
	path := t.TempDir() + "/orders.db"
	st, err := store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	const owner = "com.studio.orders__memory__restart"
	first, err := st.PrecreateOrderFamilyB(owner, "wechat_midas", "no_ads_pack", "lost_response")
	st.Close()
	if err != nil {
		t.Fatal(err)
	}

	again, err := store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	defer again.Close()
	if _, err := again.PrecreateOrderFamilyB(owner, "douyin_pay", "no_ads_pack", "other"); err != store.ErrOrderPending {
		t.Fatalf("restart lost reservation: %v", err)
	}
	retry, err := again.PrecreateOrderFamilyB(owner, "wechat_midas", "no_ads_pack", "lost_response")
	if err != nil || retry.OrderID != first.OrderID || retry.Status != "PENDING" {
		t.Fatalf("retry: %+v %v", retry, err)
	}
	if _, err := again.ConfirmOrderPushFamilyB(first.OrderID); err != nil {
		t.Fatal(err)
	}
	settled, err := again.PrecreateOrderFamilyB(owner, "wechat_midas", "no_ads_pack", "lost_response")
	if err != nil || settled.OrderID != first.OrderID || settled.Status != "PAID" {
		t.Fatalf("settled: %+v %v", settled, err)
	}
}

func TestSaveRequiredFieldsPreserveLastGoodVersion(t *testing.T) {
	for _, method := range []string{"PUT", "POST"} {
		t.Run(method, func(t *testing.T) {
			st := store.NewMemoryStore()
			defer st.Close()
			r := NewRouter(st, "")
			tok := issueToken(t, r, "com.studio.ultra|app|cas")
			write := func(body map[string]any, want int) {
				t.Helper()
				res := doJSON(t, r, method, "/v1/save", tok, body)
				if res.Code != want {
					t.Errorf("body %v: want %d, got %d %s", body, want, res.Code, res.Body.String())
				}
			}
			write(map[string]any{"expectedVersion": 0, "payloadBase64": "AQID"}, 200)
			write(map[string]any{"expectedVersion": 1}, 400)
			write(map[string]any{"expectedVersion": 1, "payloadBase64": nil}, 400)
			write(map[string]any{"expectedVersion": -1, "payloadBase64": "BAUG"}, 400)
			write(map[string]any{"bucket": "ColdArchive", "payloadBase64": "BAUG"}, 400)
			write(map[string]any{"bucket": "ColdArchive", "expectedVersion": nil, "payloadBase64": "BAUG"}, 400)
			res := doJSON(t, r, "GET", "/v1/save", tok, nil)
			var doc store.CloudSaveRecord
			if res.Code != 200 || json.Unmarshal(res.Body.Bytes(), &doc) != nil || doc.Version != 1 || doc.PayloadBase64 != "AQID" {
				t.Errorf("last good save lost: %s", res.Body.String())
			}
			// Empty content and version zero are valid only when explicitly provided.
			write(map[string]any{"bucket": "ColdArchive", "expectedVersion": 0, "payloadBase64": ""}, 200)
			write(map[string]any{"expectedVersion": 1, "payloadBase64": "BAUG"}, 200)
		})
	}
}

func TestSessionStorageOutage(t *testing.T) {
	path := t.TempDir() + "/sessions.db"
	st, err := store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	defer st.Close()
	r := NewRouter(st, "sec")
	scope := "com.studio.ultra|wx|player"
	tok := issueToken(t, r, scope)
	db, err := sql.Open("sqlite", path)
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	exec := func(query string) {
		t.Helper()
		if _, err := db.Exec(query); err != nil {
			t.Fatal(err)
		}
	}
	// Only the guest proof read fails. Do not prompt either owner to log in again.
	exec("INSERT INTO sessions VALUES ('broken', 'guest', 'unreadable')")
	proof := map[string]string{"fromGuestToken": "broken", "fromGuestScopeId": "guest", "migrationId": "migration"}
	if got := doJSON(t, r, "POST", "/v1/account/migrate-guest", tok, proof); got.Code != 503 || got.Body.String() != `{"error":"storage_unavailable"}` {
		t.Fatalf("unreadable guest session returned %d %s", got.Code, got.Body.String())
	}
	exec("DELETE FROM sessions WHERE token='broken'")
	if got := doJSON(t, r, "POST", "/v1/account/migrate-guest", tok, proof); got.Code != 401 || got.Body.String() != `{"error":"guest_session_proof_required"}` {
		t.Fatalf("missing guest session returned %d %s", got.Code, got.Body.String())
	}
	exec("ALTER TABLE sessions RENAME TO offline_sessions")
	for name, res := range map[string]*httptest.ResponseRecorder{
		"issue":  doJSON(t, r, "POST", "/v1/auth/session", "", map[string]string{"scopeId": scope}),
		"read":   doJSON(t, r, "GET", "/v1/save", tok, nil),
		"write":  doJSON(t, r, "POST", "/v1/save", tok, map[string]any{"expectedVersion": 0, "payloadBase64": "AQ=="}),
		"refund": doJSON(t, r, "POST", "/v1/iap/refund", tok, map[string]string{"orderId": "o", "revocationId": "r"}, [2]string{"X-Webhook-Secret", "sec"}),
	} {
		if res.Code != 503 || res.Body.String() != `{"error":"storage_unavailable"}` {
			t.Errorf("%s returned %d %s", name, res.Code, res.Body.String())
		}
	}
	exec("ALTER TABLE offline_sessions RENAME TO sessions")
	if got := doJSON(t, r, "GET", "/v1/save", tok, nil); got.Code != 200 || !bytes.Contains(got.Body.Bytes(), []byte(`"version":0`)) {
		t.Fatalf("original session could not recover unchanged save: %d %s", got.Code, got.Body.String())
	}
	if got := doJSON(t, r, "GET", "/v1/save", "missing", nil); got.Code != 401 {
		t.Fatalf("invalid session returned %d", got.Code)
	}
}
