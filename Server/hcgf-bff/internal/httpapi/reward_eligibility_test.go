package httpapi

import (
	"bytes"
	"encoding/json"
	"errors"
	"net/http"
	"net/http/httptest"
	"path/filepath"
	"testing"

	"github.com/hcgf/hcgf-bff/internal/store"
)

// Executable server counterpart to Order Lab's seven-gem Resume Grant.
// The fixture represents a single eligibility record from a trusted issuer.
// Renewing a proof must resolve to the SAME globally unique operation ID.
// Never accept the operation ID or payout from the client as the eligibility record.
func TestRewardEligibilityOverTLS(t *testing.T) {
	const owner = "com.studio.orders__restart__fixture"
	const operation = "event:fixture:award:42"
	const source = "rewarded_ad:resume_v1"
	grant := store.RewardGrant{ItemID: "vip_gems", Amount: 7, Origin: "Free", Authority: "Authoritative"}
	path := filepath.Join(t.TempDir(), "awards.db")
	start := func() (*store.SQLiteStore, *httptest.Server) {
		st, err := store.OpenBFFSQLite(path, false, "")
		if err != nil {
			t.Fatal(err)
		}
		st.SetRewardVerifier(func(scope, id, origin, proof string, grants []store.RewardGrant) error {
			// Replace this lookup with the platform's verification and a server-owned award record.
			if (proof != "fixture-first" && proof != "fixture-renewed") || scope != owner || id != operation || origin != source || len(grants) != 1 || grants[0] != grant {
				return errors.New("ineligible")
			}
			return nil
		})
		srv := httptest.NewTLSServer(NewRouterWithConfig(st, RouterConfig{}))
		return st, srv
	}
	st, srv := start()
	defer func() { srv.Close(); st.Close() }()
	token, err := st.IssueSession(owner)
	if err != nil {
		t.Fatal(err)
	}
	other, err := st.IssueSession("different")
	if err != nil {
		t.Fatal(err)
	}
	claim := func(auth, id, proof, origin string, items []store.RewardGrant, want int, newly bool) {
		t.Helper()
		body, err := json.Marshal(map[string]any{"operationId": id, "source": origin, "grants": items, "verificationProof": proof})
		if err != nil {
			t.Fatal(err)
		}
		req, err := http.NewRequest("POST", srv.URL+"/v1/monetization/rewards/fulfill", bytes.NewReader(body))
		if err != nil {
			t.Fatal(err)
		}
		req.Header.Set("Authorization", "Bearer "+auth)
		req.Header.Set("Content-Type", "application/json")
		resp, err := srv.Client().Do(req)
		if err != nil {
			t.Fatal(err)
		}
		defer resp.Body.Close()
		if resp.StatusCode != want {
			t.Fatalf("got %d want %d", resp.StatusCode, want)
		}
		if want == 200 {
			var result struct {
				NewlyGranted *bool
				OperationID  string
			}
			if err := json.NewDecoder(resp.Body).Decode(&result); err != nil || result.NewlyGranted == nil || *result.NewlyGranted != newly || result.OperationID != operation {
				t.Fatalf("invalid fulfillment response: %v", err)
			}
		}
		t.Logf("HTTP %d, new grant expected=%t", want, newly)
	}
	items := []store.RewardGrant{grant}
	claim(token, operation, "", source, items, 403, false)
	claim(other, operation, "fixture-first", source, items, 403, false)
	claim(token, operation, "fixture-first", "other", items, 403, false)
	claim(token, operation, "fixture-first", source, []store.RewardGrant{grant, grant}, 403, false)
	claim(token, operation, "fixture-first", source, items, 200, true)
	claim(token, "second", "fixture-first", source, items, 403, false)
	srv.Close()
	if err := st.Close(); err != nil {
		t.Fatal(err)
	}
	st, srv = start()
	claim(token, "third", "fixture-renewed", source, items, 403, false)
	claim(token, operation, "fixture-renewed", source, items, 200, false)
	claim(token, operation, "fixture-renewed", "other", items, 409, false)
	if balanceOf(t, st, owner, grant.ItemID) != 7 || balanceOf(t, st, "different", grant.ItemID) != 0 {
		t.Fatal("unexpected reward balance")
	}
	t.Log("after restart: owner=7 other=0")
}
