package store

import (
	"database/sql"
	"errors"
	"path/filepath"
	"testing"
	"time"
)

func TestReceiptVerifierRunsWithoutHoldingGlobalStoreMutex(t *testing.T) {
	dbPath := filepath.Join(t.TempDir(), "mutex.db")
	st, err := OpenBFFSQLite(dbPath, true, "")
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	defer st.Close()

	entered := make(chan struct{})
	release := make(chan struct{})
	st.SetReceiptVerifier(func(storeID, productID, receiptToken string) (ReceiptVerificationResult, error) {
		close(entered)
		<-release
		return ReceiptVerificationResult{ProviderTransactionID: "tx_nonblocking_1"}, nil
	})

	doneVerify := make(chan error, 1)
	go func() {
		_, err := st.VerifyReceiptFamilyA("player_a", "apple", "ord_nb_1", "gems_500", "rcpt_nb_1")
		doneVerify <- err
	}()

	<-entered
	otherDone := make(chan time.Duration, 1)
	start := time.Now()
	go func() {
		_, _ = st.GetWalletBalance("player_b", "vip_gems")
		otherDone <- time.Since(start)
	}()

	select {
	case d := <-otherDone:
		close(release)
		if err := <-doneVerify; err != nil {
			t.Fatalf("verify failed: %v", err)
		}
		if d > 100*time.Millisecond {
			t.Fatalf("unrelated read was delayed %v during external receipt verification", d)
		}
	case <-time.After(250 * time.Millisecond):
		close(release)
		<-doneVerify
		t.Fatalf("global store mutex remained locked across external receiptVerifier callback")
	}
}

func TestProviderTransactionIDDeduplicatesResignedReceipts(t *testing.T) {
	dbPath := filepath.Join(t.TempDir(), "txid.db")
	st, err := OpenBFFSQLite(dbPath, true, "")
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	defer st.Close()

	st.SetReceiptVerifier(func(storeID, productID, receiptToken string) (ReceiptVerificationResult, error) {
		return ReceiptVerificationResult{ProviderTransactionID: "apple_txn_unique_42"}, nil
	})

	r1, err := st.VerifyReceiptFamilyA("player_a", "apple", "ord_tx_1", "gems_500", "receipt_blob_v1")
	if err != nil {
		t.Fatalf("first verify failed: %v", err)
	}
	// Same store transaction ID with a re-signed receipt blob and different client order ID must be rejected!
	if _, err := st.VerifyReceiptFamilyA("player_a", "apple", "ord_tx_2", "gems_500", "receipt_blob_v2"); !errors.Is(err, ErrDuplicateReceipt) {
		t.Fatalf("expected ErrDuplicateReceipt for re-signed receipt with same providerTransactionId, got %v", err)
	}
	// Cross-account replay with same transaction ID must also be rejected!
	if _, err := st.VerifyReceiptFamilyA("player_b", "apple", "ord_tx_3", "gems_500", "receipt_blob_v3"); !errors.Is(err, ErrDuplicateReceipt) {
		t.Fatalf("expected ErrDuplicateReceipt for cross-account replay, got %v", err)
	}
	// Idempotent retry with same owner/product/clientOrderId returns original order.
	rRetry, err := st.VerifyReceiptFamilyA("player_a", "apple", "ord_tx_1", "gems_500", "receipt_blob_v2")
	if err != nil || rRetry.OrderID != r1.OrderID {
		t.Fatalf("expected idempotent return of %s, got rec=%v err=%v", r1.OrderID, rRetry, err)
	}
}

func TestOpenBFFSQLiteHonorsBusyTimeoutDuringInitialLock(t *testing.T) {
	dbPath := filepath.Join(t.TempDir(), "busy.db")
	holder, err := sql.Open("sqlite", dbPath)
	if err != nil {
		t.Fatalf("holder open: %v", err)
	}
	defer holder.Close()
	tx, err := holder.Begin()
	if err != nil {
		t.Fatalf("begin: %v", err)
	}
	if _, err := tx.Exec(`CREATE TABLE tmp_lock(x INT)`); err != nil {
		t.Fatalf("lock exec: %v", err)
	}
	go func() {
		time.Sleep(150 * time.Millisecond)
		_ = tx.Rollback()
	}()

	st2, err := OpenBFFSQLite(dbPath, true, "")
	if err != nil {
		t.Fatalf("OpenBFFSQLite failed despite busy_timeout: %v", err)
	}
	_ = st2.Close()
}

func TestRetiredGuestReadEndpointsRejectWithErrGuestMigrated(t *testing.T) {
	dbPath := filepath.Join(t.TempDir(), "retired_reads.db")
	st, err := OpenBFFSQLite(dbPath, true, "")
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	defer st.Close()

	guest := "com.studio.game__native__guest_r1"
	member := "com.studio.game__native__member_r1"
	if _, err := st.PutSaveBucketCAS(guest, "HotProgress", 0, "AQID"); err != nil {
		t.Fatalf("seed save: %v", err)
	}
	if err := st.MigrateGuest(guest, member, "mig_r1"); err != nil {
		t.Fatalf("migrate: %v", err)
	}
	if _, _, err := st.GetSaveBucket(guest, "HotProgress"); !errors.Is(err, ErrGuestMigrated) {
		t.Fatalf("GetSaveBucket expected ErrGuestMigrated, got %v", err)
	}
	if _, err := st.GetWalletBalance(guest, "vip_gems"); !errors.Is(err, ErrGuestMigrated) {
		t.Fatalf("GetWalletBalance expected ErrGuestMigrated, got %v", err)
	}
	if _, _, err := st.MonetizationState(guest); !errors.Is(err, ErrGuestMigrated) {
		t.Fatalf("MonetizationState expected ErrGuestMigrated, got %v", err)
	}
}

func TestOrderReservationLookupAndRewardValidation(t *testing.T) {
	dbPath := filepath.Join(t.TempDir(), "resv.db")
	st, err := OpenBFFSQLite(dbPath, true, "")
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	defer st.Close()

	scope := "com.studio.game__wechat__p1"
	if _, err := st.GetOrderByIdempotencyKey(scope, "req_missing"); !errors.Is(err, ErrNotFound) {
		t.Fatalf("expected ErrNotFound, got %v", err)
	}
	ord, err := st.PrecreateOrderFamilyB(scope, "wechat_midas", "gems_500", "req_exists_1")
	if err != nil {
		t.Fatalf("precreate: %v", err)
	}
	found, err := st.GetOrderByIdempotencyKey(scope, "req_exists_1")
	if err != nil || found.OrderID != ord.OrderID {
		t.Fatalf("expected %s, got %v err=%v", ord.OrderID, found, err)
	}
	if _, _, err := st.FulfillAuthoritativeReward(scope, "rv:bad_origin", "rewarded_ad:test", "", []RewardGrant{
		{ItemID: "vip_gems", Amount: 5, Origin: "Bogus", Authority: "Authoritative"},
	}); !errors.Is(err, ErrInvalidArgument) {
		t.Fatalf("expected ErrInvalidArgument for invalid origin, got %v", err)
	}
	if _, _, err := st.FulfillAuthoritativeReward(scope, "rv:bad_auth", "rewarded_ad:test", "", []RewardGrant{
		{ItemID: "vip_gems", Amount: 5, Origin: "Free", Authority: "Local"},
	}); !errors.Is(err, ErrInvalidArgument) {
		t.Fatalf("expected ErrInvalidArgument for non-Authoritative grant, got %v", err)
	}
}
