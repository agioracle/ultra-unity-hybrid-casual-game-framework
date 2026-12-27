package httpapi

import (
	"database/sql"
	"net/http/httptest"
	"testing"

	"github.com/hcgf/hcgf-bff/internal/store"
)

func TestFrozenBundleStorageRecovery(t *testing.T) {
	path := t.TempDir() + "/bundle.db"
	st, err := store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	defer st.Close()
	r := NewRouter(st, "fixture")
	const scope = "com.studio.orders__memory__bundle"
	token := issueToken(t, r, scope)
	db, err := sql.Open("sqlite", path)
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	order, err := st.PrecreateOrderFamilyB(scope, "wechat_midas", "starter_pack", "pack-1")
	if err != nil {
		t.Fatal(err)
	}
	var frozen string
	if err := db.QueryRow("SELECT grants_json FROM iap_orders WHERE order_id=?", order.OrderID).Scan(&frozen); err != nil {
		t.Fatal(err)
	}
	replace := func(value string) {
		t.Helper()
		if _, err := db.Exec("UPDATE iap_orders SET grants_json=? WHERE order_id=?", value, order.OrderID); err != nil {
			t.Fatal(err)
		}
	}
	check := func(status string, coins, gems int64, rights bool, events int) {
		t.Helper()
		var actual string
		var n int
		if err := db.QueryRow("SELECT status FROM iap_orders WHERE order_id=?", order.OrderID).Scan(&actual); err != nil {
			t.Fatal(err)
		}
		if err := db.QueryRow("SELECT count(*) FROM revocations").Scan(&n); err != nil {
			t.Fatal(err)
		}
		c, g := balanceOf(t, st, scope, "coins"), balanceOf(t, st, scope, "gems")
		if actual != status || c != coins || g != gems || st.HasEntitlement(scope, "starter_pack") != rights || n != events {
			t.Fatalf("got status %s coins %d gems %d events %d", actual, c, g, n)
		}
	}
	expect := func(res *httptest.ResponseRecorder, status int) {
		t.Helper()
		if res.Code != status || status == 503 && res.Body.String() != `{"error":"storage_unavailable"}` {
			t.Errorf("expected %d, got %d", status, res.Code)
		}
	}
	hook := func(route string) *httptest.ResponseRecorder {
		return doJSON(t, r, "POST", "/v1/iap/"+route, "", map[string]string{"orderId": order.OrderID, "revocationId": "refund-1"}, [2]string{"X-Webhook-Secret", "fixture"})
	}
	for _, bad := range []string{frozen[:len(frozen)-1], "null", "", `[{"itemId":"coins","amount":2000,"origin":"Paid","authority":"Local"}]`, "[]", " ", `[{"itemId":"coins","amount":2000,"origin":"Paid","authority":"Local"},{}]`, `[{"itemId":"coins","amount":2000,"origin":"Paid","authority":"Unknown"}]`} {
		replace(bad)
		expect(doJSON(t, r, "GET", "/v1/iap/orders/"+order.OrderID, token, nil), 503)
		expect(hook("webhook/push"), 503)
		check("PENDING", 0, 0, false, 0)
	}
	replace(frozen)
	expect(hook("webhook/push"), 200)
	expect(hook("webhook/push"), 200)
	check("PAID", 2000, 50, true, 0)
	replace("{")
	expect(hook("refund"), 503)
	check("PAID", 2000, 50, true, 0)
	replace(frozen)
	expect(hook("refund"), 200)
	expect(hook("refund"), 200)
	check("REFUNDED", 0, 0, false, 1)
	replace("null")
	for _, route := range []string{"/v1/monetization/state", "/v1/account/entitlements"} {
		expect(doJSON(t, r, "GET", route, token, nil), 503)
	}
	replace(frozen)
	if rows := revocationsOf(t, st, scope); len(rows) != 1 || len(rows[0].LocalPaid) != 2 {
		t.Fatal("incomplete reversal after repair")
	}
}

func TestInvalidCatalogGrantDoesNotDropPartOfBundle(t *testing.T) {
	for _, raw := range []string{
		`[{"productId":"pack","grants":[{"itemId":"coins","amount":1},{"itemId":"gems","amount":"invalid"}]}]`,
		`[{"ProductId":"pack","ServerGrantItemId":"coins","ServerGrantAmount":"invalid"}]`,
		`[{"productId":"pack","grants":[{"itemId":"coins","amount":1},{"itemId":"gems","amount":0}]}]`,
	} {
		if _, err := store.ParseCatalogJSON([]byte(raw)); err == nil {
			t.Error("partial catalog accepted")
		}
	}
	st := store.NewMemoryStore()
	defer st.Close()
	if err := st.SetCatalog([]store.ProductCatalogItem{{ProductID: "pack", Grants: []store.RewardGrant{{ItemID: "coins", Amount: 1, Origin: "Unrecognized"}}}}); err == nil {
		t.Fatal("invalid grant installed")
	}
	if _, err := st.PrecreateOrderFamilyB("player", "wechat_midas", "starter_pack", "pack-2"); err != nil {
		t.Fatal("previous catalog lost", err)
	}
}

// Simulate reopening a pre-0006 database with both pre-bundle and modern orders.
func TestFrozenOrderUpgradeAndReceiptReplay(t *testing.T) {
	path := t.TempDir() + "/upgrade.db"
	st, err := store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	st.BindRouterMode(true)
	const scope = "upgrade"
	legacy, err := st.PrecreateOrderFamilyB(scope, "wechat_midas", "gems_500", "legacy")
	if err != nil {
		t.Fatal(err)
	}
	paid, err := st.VerifyReceiptFamilyA(scope, "apple", "bundle", "starter_pack", "test-receipt")
	if err != nil {
		t.Fatal(err)
	}
	if err := st.Close(); err != nil {
		t.Fatal(err)
	}
	db, err := sql.Open("sqlite", path)
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	exec := func(q string, args ...any) {
		t.Helper()
		if _, err := db.Exec(q, args...); err != nil {
			t.Fatal(err)
		}
	}
	exec("UPDATE iap_orders SET grants_json='' WHERE order_id=?", legacy.OrderID)
	exec("ALTER TABLE iap_orders DROP COLUMN grant_count")
	exec("DELETE FROM schema_migrations WHERE version='0006_frozen_grants.sql'")
	st, err = store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	defer st.Close()
	r := NewRouter(st, "fixture")
	tok := issueToken(t, r, scope)
	old, err := st.ConfirmOrderPushFamilyB(legacy.OrderID)
	if err != nil || len(old.Grants) != 1 || old.Grants[0].Amount != 500 || balanceOf(t, st, scope, "gems") != 550 {
		t.Fatal("legacy grant not restored", err)
	}
	var frozen string
	var count int
	if err := db.QueryRow("SELECT grants_json,grant_count FROM iap_orders WHERE order_id=?", paid.OrderID).Scan(&frozen, &count); err != nil || count != 2 {
		t.Fatal("missing bundle count", err)
	}
	replay := func(status int) {
		t.Helper()
		result := doJSON(t, r, "POST", "/v1/iap/verify-receipt", tok, map[string]string{"clientOrderId": "bundle", "productId": "starter_pack", "storeId": "apple", "receiptToken": "test-receipt"})
		if result.Code != status || balanceOf(t, st, scope, "gems") != 550 || balanceOf(t, st, scope, "coins") != 2000 {
			t.Fatalf("receipt replay returned %d, want %d with unchanged wallet", result.Code, status)
		}
	}
	exec("UPDATE iap_orders SET grants_json=json_remove(grants_json,'$[1]') WHERE order_id=?", paid.OrderID)
	replay(503)
	exec("UPDATE iap_orders SET grants_json=? WHERE order_id=?", frozen, paid.OrderID)
	replay(200)
}

func TestRefundRequiresConsistentOrder(t *testing.T) {
	path := t.TempDir() + "/refund.db"
	st, err := store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	defer st.Close()
	r := NewRouter(st, "fixture")
	const scope = "com.studio.orders__memory__refund"
	token := issueToken(t, r, scope)
	db, err := sql.Open("sqlite", path)
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	order, err := st.VerifyReceiptFamilyA(scope, "apple", "bundle", "starter_pack", "fixture-receipt")
	if err != nil {
		t.Fatal(err)
	}
	change := func(column, value string) {
		t.Helper()
		res, err := db.Exec("UPDATE iap_orders SET "+column+"=? WHERE order_id=?", value, order.OrderID)
		if err != nil {
			t.Fatal(err)
		}
		if n, err := res.RowsAffected(); err != nil || n != 1 {
			t.Fatal("missing fixture order")
		}
	}
	refund := func(status int) {
		t.Helper()
		res := doJSON(t, r, "POST", "/v1/iap/refund", "", map[string]string{"orderId": order.OrderID, "revocationId": "reverse-1"}, [2]string{"X-Webhook-Secret", "fixture"})
		if res.Code != status {
			t.Errorf("refund got %d, want %d", res.Code, status)
		}
	}
	change("status", "UNKNOWN")
	refund(503)
	if balanceOf(t, st, scope, "coins") != 2000 || balanceOf(t, st, scope, "gems") != 50 || !st.HasEntitlement(scope, "starter_pack") {
		t.Error("unexpected status revoked paid balance or entitlement")
	}
	change("status", "PAID")
	refund(200)
	views := func(status int) {
		t.Helper()
		for _, route := range []string{"/v1/account/entitlements", "/v1/monetization/state"} {
			res := doJSON(t, r, "GET", route, token, nil)
			if res.Code != status || status == 503 && res.Body.String() != `{"error":"storage_unavailable"}` {
				t.Errorf("%s got %d want %d", route, res.Code, status)
			}
		}
	}
	change("scope_id", "unrelated")
	views(503)
	refund(503)
	change("scope_id", scope)
	change("status", "PAID")
	views(503)
	refund(503)
	if _, err := st.ProcessRefund(scope, order.OrderID, "alias"); err == nil {
		t.Fatal("second event on inconsistent paid order")
	}
	change("status", "REFUNDED")
	change("entitlement_id", "different")
	if _, err := st.ProcessRefund(scope, order.OrderID, "alias"); err == nil {
		t.Fatal("second event on mismatched entitlement")
	}
	views(503)
	refund(503)
	change("entitlement_id", "starter_pack")
	refund(200)
	views(200)
	if rows := revocationsOf(t, st, scope); len(rows) != 1 || len(rows[0].LocalPaid) != 2 || rows[0].ClientOrderID != "bundle" {
		t.Fatal("repaired refund did not include both items")
	}
	if _, err := db.Exec("DELETE FROM iap_orders WHERE order_id=?", order.OrderID); err != nil {
		t.Fatal(err)
	}
	views(503)
}

func TestCancelledOrderCannotBeReactivatedByPush(t *testing.T) {
	path := t.TempDir() + "/cancelled.db"
	st, err := store.NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	defer st.Close()
	db, err := sql.Open("sqlite", path)
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	const scope = "com.studio.orders__memory__cancelled"
	r := NewRouter(st, "fixture")
	token := issueToken(t, r, scope)
	order, err := st.PrecreateOrderFamilyB(scope, "wechat_midas", "starter_pack", "pack-1")
	if err != nil {
		t.Fatal(err)
	}
	if _, err := st.ProcessRefund(scope, order.OrderID, "cancel"); err != nil {
		t.Fatal(err)
	}
	exec := func(query string) {
		t.Helper()
		if _, err := db.Exec(query); err != nil {
			t.Fatal(err)
		}
	}
	check := func(status int) {
		t.Helper()
		for _, route := range []string{"/v1/account/entitlements", "/v1/monetization/state", "/v1/iap/orders/" + order.OrderID} {
			res := doJSON(t, r, "GET", route, token, nil)
			if res.Code != status {
				t.Errorf("%s got %d want %d", route, res.Code, status)
			}
		}
		if _, err := st.PrecreateOrderFamilyB(scope, "wechat_midas", "starter_pack", "pack-1"); (err == nil) != (status == 200) {
			t.Errorf("unexpected precreate result for %d", status)
		}
		res := doJSON(t, r, "POST", "/v1/iap/webhook/push", "", map[string]string{"orderId": order.OrderID}, [2]string{"X-Webhook-Secret", "fixture"})
		if res.Code != status {
			t.Errorf("push got %d want %d", res.Code, status)
		}
		if balanceOf(t, st, scope, "coins") != 0 || balanceOf(t, st, scope, "gems") != 0 || st.HasEntitlement(scope, "starter_pack") {
			t.Error("cancelled order granted")
		}
	}
	exec("CREATE TABLE saved AS SELECT * FROM revocations")
	exec("DELETE FROM revocations")
	check(503)
	exec("INSERT INTO revocations SELECT * FROM saved")
	check(200)
	exec("UPDATE iap_orders SET status='PENDING'")
	check(503)
	exec("UPDATE iap_orders SET status='CANCELLED'")
	check(200)
}
