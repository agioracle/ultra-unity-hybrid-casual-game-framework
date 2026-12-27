package httpapi

import (
	"path/filepath"
	"testing"

	"github.com/hcgf/hcgf-bff/internal/store"
)

func TestRouterModeIsolation(t *testing.T) {
	for _, tc := range []struct {
		name            string
		persistent, dev bool
	}{
		{"memory-development", false, true}, {"memory-production", false, false},
		{"file-development", true, true}, {"file-production", true, false},
	} {
		t.Run(tc.name, func(t *testing.T) {
			var st *store.SQLiteStore
			if tc.persistent {
				var err error
				st, err = store.OpenBFFSQLite(filepath.Join(t.TempDir(), "session.db"), tc.dev, "")
				if err != nil {
					t.Fatal(err)
				}
			} else {
				st = store.NewMemoryStore()
			}
			defer st.Close()
			cfg := RouterConfig{AllowInsecureDevAuth: tc.dev}
			rejectOther := func() {
				t.Helper()
				defer func() {
					if got := recover(); got != "BFF store and router environments differ" {
						t.Errorf("expected environment rejection, got %v", got)
					}
				}()
				NewRouterWithConfig(st, RouterConfig{AllowInsecureDevAuth: !tc.dev})
			}
			if tc.persistent {
				rejectOther()
			}
			original := NewRouterWithConfig(st, cfg)
			NewRouterWithConfig(st, cfg)
			rejectOther()
			token, err := st.IssueSession("fixture")
			if err != nil {
				t.Fatal(err)
			}
			want := 501
			if tc.dev {
				want = 200
			}
			for path, body := range map[string]any{
				"/v1/iap/verify-receipt":           map[string]string{"storeId": "apple", "productId": "gems_500", "receiptToken": "fixture", "clientOrderId": "fixture"},
				"/v1/monetization/rewards/fulfill": map[string]any{"operationId": "test", "grants": []store.RewardGrant{{ItemID: "stars", Amount: 7}}},
			} {
				if res := doJSON(t, original, "POST", path, token, body); res.Code != want {
					t.Errorf("%s got %d want %d", path, res.Code, want)
				}
			}
			if !tc.dev && (balanceOf(t, st, "fixture", "stars") != 0 || balanceOf(t, st, "fixture", "gems") != 0) {
				t.Error("production wallet changed")
			}
		})
	}
}
