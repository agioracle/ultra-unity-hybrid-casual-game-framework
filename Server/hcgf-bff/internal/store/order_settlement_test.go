package store

import (
	"encoding/json"
	"path/filepath"
	"testing"
)

func TestOrderOwnsAuthoritativeGrant(t *testing.T) {
	for _, kind := range []string{"receipt", "push"} {
		t.Run(kind, func(t *testing.T) {
			path := filepath.Join(t.TempDir(), "orders.db")
			open := func() *SQLiteStore {
				s, err := NewSQLiteStore(path)
				if err != nil {
					t.Fatal(err)
				}
				s.BindRouterMode(true)
				grants := []RewardGrant{{ItemID: "auditcoins", Amount: 7, Origin: "Paid", Authority: "Authoritative"}}
				if kind == "push" {
					grants = append(grants, RewardGrant{ItemID: "ticket", Amount: 1, Origin: "Paid", Authority: "Local"})
				}
				if err = s.SetCatalog([]ProductCatalogItem{{ProductID: "audit", Kind: "Consumable", Grants: grants, PriceUsd: 1, Currency: "USD"}}); err != nil {
					t.Fatal(err)
				}
				return s
			}
			s := open()
			defer func() { s.Close() }()
			pay := func() *OrderRecord {
				if kind == "receipt" {
					o, e := s.VerifyReceiptFamilyA("guest", "mock", "audit1", "audit", "test-receipt")
					if e != nil {
						t.Fatal(e)
					}
					return o
				}
				reservation, e := s.PrecreateOrderFamilyB("guest", "mock", "audit", "key")
				if e != nil {
					t.Fatal(e)
				}
				o, e := s.ConfirmOrderPushFamilyB(reservation.OrderID)
				if e != nil {
					t.Fatal(e)
				}
				return o
			}
			balance := func(want int64) {
				n, e := s.GetWalletBalance("guest", "auditcoins")
				if e != nil || n != want {
					t.Fatalf("wallet=%d want %d err=%v", n, want, e)
				}
			}
			first := pay()
			balance(7)
			s.Close()
			s = open()
			o := pay()
			if o.OrderID != first.OrderID || o.Status != "PAID" {
				t.Fatal("lost response replay did not recover paid order")
			}
			for _, keys := range [][2]string{{"iap:audit1", "iap:audit"}, {"iap:audit1", "other"}, {"other", "iap:audit"}} {
				if _, _, e := s.FulfillAuthoritativeReward("guest", keys[0], keys[1], "", o.Grants); e != ErrInvalidArgument {
					t.Fatalf("IAP resubmission via rewards: %v", e)
				}
			}
			balance(7)
			if _, e := s.ProcessRefund("guest", o.OrderID, "rev1"); e != nil {
				t.Fatal(e)
			}
			balance(0)
			pending, e := s.PrecreateOrderFamilyB("guest", "mock", "audit", "unpaid")
			if e != nil {
				t.Fatal(e)
			}
			if _, e = s.ProcessRefund("guest", pending.OrderID, "rev2"); e != nil {
				t.Fatal(e)
			}
			_, events, e := s.MonetizationState("guest")
			if e != nil || len(events) != 2 {
				t.Fatalf("events=%v err=%v", events, e)
			}
			want := map[string]string{o.OrderID: "REFUNDED", pending.OrderID: "CANCELLED"}
			for _, event := range events {
				data, err := json.Marshal(event)
				if err != nil {
					t.Fatal(err)
				}
				var wire struct {
					OrderID   string        `json:"orderId"`
					Status    string        `json:"orderStatus"`
					LocalPaid []RewardGrant `json:"localPaid"`
				}
				if err = json.Unmarshal(data, &wire); err != nil || wire.Status == "" || wire.Status != want[wire.OrderID] {
					t.Fatalf("bad status %s", data)
				}
				if wire.Status == "CANCELLED" && len(wire.LocalPaid) != 0 {
					t.Fatalf("unpaid cancellation had paid reversal %s", data)
				}
				delete(want, wire.OrderID)
			}
			balance(0)
		})
	}
}

func TestReceiptOverflowRetry(t *testing.T) {
	s, err := NewSQLiteStore(filepath.Join(t.TempDir(), "overflow.db"))
	if err != nil {
		t.Fatal(err)
	}
	defer s.Close()
	s.BindRouterMode(true)
	if _, err = s.db.Exec("INSERT INTO wallets(scope_id,item_id,balance) VALUES('guest','gems',9223372036854775807)"); err != nil {
		t.Fatal(err)
	}
	pay := func() (*OrderRecord, error) {
		return s.VerifyReceiptFamilyA("guest", "mock", "retry", "no_ads_pack", "retry-receipt")
	}
	if _, err = pay(); err != ErrWalletOverflow {
		t.Fatalf("expected wallet overflow: %v", err)
	}
	var count int
	if err = s.db.QueryRow("SELECT COUNT(*) FROM iap_orders").Scan(&count); err != nil || count != 0 {
		t.Fatalf("partial order %d: %v", count, err)
	}
	if rights, _, err := s.MonetizationState("guest"); err != nil || len(rights) != 0 {
		t.Fatalf("partial entitlement %v: %v", rights, err)
	}
	if _, err = s.db.Exec("UPDATE wallets SET balance=0 WHERE scope_id='guest' AND item_id='gems'"); err != nil {
		t.Fatal(err)
	}
	for i := 0; i < 2; i++ {
		if o, e := pay(); e != nil || o.Status != "PAID" {
			t.Fatalf("receipt retry %v: %v", o, e)
		}
		if n, e := s.GetWalletBalance("guest", "gems"); e != nil || n != 100 {
			t.Fatalf("wallet %d: %v", n, e)
		}
	}
}
