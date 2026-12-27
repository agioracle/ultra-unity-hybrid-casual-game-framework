package httpapi

import (
	"encoding/json"
	"testing"

	"github.com/hcgf/hcgf-bff/internal/store"
)

func TestMigrationOrderKeys(t *testing.T) {
	for _, scenario := range []string{"client", "guest-alias", "member-alias", "precreate", "separate-namespaces", "empty"} {
		t.Run(scenario, func(t *testing.T) {
			st := store.NewMemoryStore()
			defer st.Close()
			r := NewRouter(st, "")
			const guest = "game__app__guest"
			const member = "game__app__member"
			old, current := issueToken(t, r, guest), issueToken(t, r, member)
			purchase := func(scope, key string) string {
				t.Helper()
				o, err := st.VerifyReceiptFamilyA(scope, "apple", key, "gems_500", "receipt-"+scope)
				if err != nil {
					t.Fatal(err)
				}
				return o.OrderID
			}
			reserve := func(scope, key string) string {
				t.Helper()
				o, err := st.PrecreateOrderFamilyB(scope, "wechat_midas", "gems_500", key)
				if err != nil {
					t.Fatal(err)
				}
				return o.OrderID
			}
			switch scenario {
			case "client":
				purchase(guest, "same")
				purchase(member, "same")
			case "guest-alias":
				purchase(guest, reserve(member, "member"))
			case "member-alias":
				purchase(member, reserve(guest, "guest"))
			case "precreate":
				reserve(guest, "same")
				reserve(member, "same")
			case "separate-namespaces":
				purchase(guest, "same")
				reserve(member, "same")
			case "empty":
				purchase(guest, "")
				purchase(member, "")
			}
			if _, err := st.PutSaveCAS(guest, 0, "AQID"); err != nil {
				t.Fatal(err)
			}
			body := map[string]string{"fromGuestToken": old, "fromGuestScopeId": guest, "migrationId": "test"}
			move := func(token string) int {
				t.Helper()
				res := doJSON(t, r, "POST", "/v1/account/migrate-guest", token, body)
				if res.Code == 409 {
					var out struct{ Error string }
					if json.Unmarshal(res.Body.Bytes(), &out) != nil || out.Error != "operation_owner_conflict" {
						t.Error("incorrect conflict reason")
					}
				}
				return res.Code
			}
			if scenario == "empty" || scenario == "separate-namespaces" {
				if got := move(current); got != 200 {
					t.Fatalf("unrelated keys blocked: %d", got)
				}
				return
			}
			if got := move(current); got != 409 {
				t.Fatalf("conflicting migration returned %d, want 409", got)
			}
			if save, found, err := st.GetSave(guest); err != nil || !found || save.PayloadBase64 != "AQID" {
				t.Fatal("guest data lost")
			}
			if _, found, err := st.GetSave(member); err != nil || found {
				t.Fatal("member changed")
			}
			// A rejected attempt cannot consume the ID or retire the source.
			next := issueToken(t, r, "game__app__clean")
			if move(next) != 200 || move(next) != 200 {
				t.Fatal("recovery or replay failed")
			}
		})
	}
}
