package httpapi

import (
	"encoding/json"
	"strings"
	"testing"

	"github.com/hcgf/hcgf-bff/internal/store"
)

func TestRefundOperationKeys(t *testing.T) {
	st := store.NewMemoryStore()
	defer st.Close()
	r := NewRouter(st, "fixture")
	const scope = "orders__fixture__owner"
	token := issueToken(t, r, scope)
	const alphabet = "AZaz09_.:-"
	client := alphabet + strings.Repeat("x", 153-len(alphabet))
	event := alphabet + strings.Repeat("y", 160-len(alphabet))
	for _, bad := range []string{" ", " starts", "ends ", "a/b", "a+b", "line\nbreak", "退款", "a\x00b", client + "x"} {
		res := doJSON(t, r, "POST", "/v1/iap/verify-receipt", token, map[string]string{
			"storeId": "apple", "clientOrderId": bad, "productId": "gems_500", "receiptToken": "invalid-" + bad})
		if res.Code != 400 {
			t.Errorf("client key length %d: got %d want 400", len(bad), res.Code)
		}
	}
	if balanceOf(t, st, scope, "gems") != 0 {
		t.Error("invalid order keys credited wallet")
	}
	res := doJSON(t, r, "POST", "/v1/iap/verify-receipt", token, map[string]string{
		"storeId": "apple", "clientOrderId": client, "productId": "gems_500", "receiptToken": "valid"})
	var order store.OrderRecord
	if res.Code != 200 || json.Unmarshal(res.Body.Bytes(), &order) != nil || order.ClientOrderID != client {
		t.Fatal("max client order rejected")
	}
	refund := func(id string) int {
		return doJSON(t, r, "POST", "/v1/iap/refund", "", map[string]string{"orderId": order.OrderID, "revocationId": id}, [2]string{"X-Webhook-Secret", "fixture"}).Code
	}
	for _, bad := range []string{"", " ", " leading", "trailing ", "event/1", "event+1", "event\n2", "退款", "a\x00b", event + "y"} {
		if code := refund(bad); code != 400 {
			t.Errorf("refund key length %d: got %d want 400", len(bad), code)
		}
	}
	if len(revocationsOf(t, st, scope)) != 0 || balanceOf(t, st, scope, "gems") != 500 {
		t.Error("bad refund changed state")
	}
	if refund(event) != 200 || refund(event) != 200 {
		t.Fatal("maximum refund key or replay failed")
	}
	rows := revocationsOf(t, st, scope)
	if len(rows) != 1 || rows[0].ClientOrderID != client || rows[0].RevocationID != event || len(rows[0].LocalPaid) != 1 || rows[0].LocalPaid[0].Amount != 500 || balanceOf(t, st, scope, "gems") != 0 {
		t.Error("expected one refund with original client ID and local paid details")
	}
}
