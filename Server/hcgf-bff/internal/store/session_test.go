package store

import (
	"path/filepath"
	"testing"
	"time"
)

func TestIssueSessionPrunesAbandonedSessionsAcrossRestart(t *testing.T) {
	path := filepath.Join(t.TempDir(), "sessions.db")
	s, err := NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}
	defer func() {
		if s != nil {
			s.Close()
		}
	}()
	older, err := s.IssueSession("owner")
	if err != nil {
		t.Fatal(err)
	}
	// A client may never receive the response, so it will never present this token.
	if _, err := s.db.Exec("UPDATE sessions SET created_at_ms = ?", time.Now().UnixMilli()-SessionTTLMs-1000); err != nil {
		t.Fatal(err)
	}
	if err := s.Close(); err != nil {
		t.Fatal(err)
	}
	s, err = NewSQLiteStore(path)
	if err != nil {
		t.Fatal(err)
	}

	first, err := s.IssueSession("owner")
	if err != nil {
		t.Fatal(err)
	}
	var n int
	if err := s.db.QueryRow("SELECT COUNT(*) FROM sessions WHERE token = ?", older).Scan(&n); err != nil || n != 0 {
		t.Fatalf("unclaimed expired session count = %d, err = %v", n, err)
	}
	second, err := s.IssueSession("owner")
	if err != nil {
		t.Fatal(err)
	}
	if _, err := s.IssueSession("other"); err != nil {
		t.Fatal(err)
	}
	for _, tok := range []string{first, second} {
		if owner, err := s.ResolveSession(tok); err != nil || owner != "owner" {
			t.Fatal("active device lost its session")
		}
	}
}

func TestIssueSessionBoundedExpiryAndRollback(t *testing.T) {
	s, err := NewSQLiteStore(":memory:")
	if err != nil {
		t.Fatal(err)
	}
	defer s.Close()
	_, err = s.db.Exec(`WITH RECURSIVE ids(n) AS (
		VALUES(1) UNION ALL SELECT n+1 FROM ids WHERE n<65
	) INSERT INTO sessions SELECT 'old-' || n, 'stale', n FROM ids`)
	if err != nil {
		t.Fatal(err)
	}
	check := func(expired, live int) {
		t.Helper()
		var old, current int
		if err := s.db.QueryRow("SELECT COUNT(*) FROM sessions WHERE scope_id='stale'").Scan(&old); err != nil {
			t.Fatal(err)
		}
		if err := s.db.QueryRow("SELECT COUNT(*) FROM sessions WHERE scope_id='live'").Scan(&current); err != nil {
			t.Fatal(err)
		}
		if old != expired || current != live {
			t.Fatalf("expired/live = %d/%d, want %d/%d", old, current, expired, live)
		}
	}
	if _, err := s.db.Exec(`CREATE TRIGGER reject_insert BEFORE INSERT ON sessions BEGIN SELECT RAISE(ABORT,'injected'); END`); err != nil {
		t.Fatal(err)
	}
	if tok, err := s.IssueSession("live"); err == nil || tok != "" {
		t.Fatal("issued token despite failed insert")
	}
	check(65, 0)
	if _, err := s.db.Exec("DROP TRIGGER reject_insert"); err != nil {
		t.Fatal(err)
	}
	if _, err := s.IssueSession("live"); err != nil {
		t.Fatal(err)
	}
	check(1, 1)
	if _, err := s.ResolveSession("old-65"); err != ErrNotFound {
		t.Fatal("expired token was accepted")
	}
	check(0, 1)
}
