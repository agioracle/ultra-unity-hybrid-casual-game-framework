package store

import (
	"errors"
	"path/filepath"
	"testing"
)

// Let a second connection commit between the first lookup and the write.
// The two instances do not share a mutex, as during a rolling restart.
func TestRewardCommittedDuringVerification(t *testing.T) {
	path := filepath.Join(t.TempDir(), "shared.db")
	open := func() *SQLiteStore {
		s, err := NewSQLiteStore(path)
		if err != nil {
			t.Fatal(err)
		}
		t.Cleanup(func() { s.Close() })
		return s
	}
	first, winner := open(), open()
	winner.SetAllowInsecureDevReceipts(true)
	for _, tc := range []struct {
		name, owner, source string
		amount              int64
		conflict            bool
	}{
		{"same", "a", "level", 7, false},
		{"owner", "b", "level", 7, true},
		{"source", "a", "other", 7, true},
		{"amount", "a", "level", 8, true},
	} {
		t.Run(tc.name, func(t *testing.T) {
			item := "stars_" + tc.name
			var accepted *AuthoritativeRewardRecord
			first.SetRewardVerifier(func(_, operation, _, _ string, _ []RewardGrant) error {
				rec, granted, err := winner.FulfillAuthoritativeReward("a", operation, "level", "", []RewardGrant{{ItemID: item, Amount: 7}})
				if err != nil || !granted {
					t.Fatalf("winner: granted=%v err=%v", granted, err)
				}
				accepted = rec
				return nil
			})
			rec, granted, err := first.FulfillAuthoritativeReward(tc.owner, tc.name, tc.source, "", []RewardGrant{{ItemID: item, Amount: tc.amount}})
			if granted || accepted == nil {
				t.Fatal("only the other connection may grant")
			}
			if tc.conflict {
				if !errors.Is(err, ErrOperationConflict) || rec != nil {
					t.Fatalf("expected operation conflict, got %v", err)
				}
			} else if err != nil || rec == nil || rec.CreatedAtMs != accepted.CreatedAtMs || rec.ScopeID != "a" || len(rec.Grants) != 1 || rec.Grants[0] != accepted.Grants[0] {
				t.Fatalf("did not return the committed reward: %v", err)
			}
			for owner, want := range map[string]int64{"a": 7, "b": 0} {
				if got, err := first.GetWalletBalance(owner, item); err != nil || got != want {
					t.Fatalf("wallet %s=%d, want %d, err=%v", owner, got, want, err)
				}
			}
		})
	}
}
