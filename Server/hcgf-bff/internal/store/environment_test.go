package store

import (
	"database/sql"
	"os"
	"path/filepath"
	"testing"
)

func TestSQLiteEnvironmentLegacyAdoption(t *testing.T) {
	for _, mode := range []string{"development", "production"} {
		t.Run(mode, func(t *testing.T) {
			dev := mode == "development"
			other := "development"
			if dev {
				other = "production"
			}
			dir := t.TempDir()
			path := filepath.Join(dir, "legacy.db")
			old, err := NewSQLiteStore(path)
			if err != nil {
				t.Fatal(err)
			}
			if _, err := old.PutSaveCAS("old", 0, "AQID"); err != nil {
				t.Fatal(err)
			}
			if err := old.Close(); err != nil {
				t.Fatal(err)
			}
			reject := func(development bool, mark string) {
				t.Helper()
				if s, err := OpenBFFSQLite(path, development, mark); err == nil {
					s.Close()
					t.Fatalf("unexpected open with development=%v, adoption=%q", development, mark)
				}
			}
			reject(dev, "")
			reject(dev, other)
			s, err := OpenBFFSQLite(path, dev, mode)
			if err != nil {
				t.Fatal(err)
			}
			if err := s.Close(); err != nil {
				t.Fatal(err)
			}
			renamed := filepath.Join(dir, "renamed.db")
			if err := os.Rename(path, renamed); err != nil {
				t.Fatal(err)
			}
			path = renamed
			reject(!dev, other)
			reopened, err := OpenBFFSQLite(path, dev, "")
			if err != nil {
				t.Fatal(err)
			}
			defer reopened.Close()
			save, found, err := reopened.GetSave("old")
			if err != nil || !found || save.Version != 1 || save.PayloadBase64 != "AQID" {
				t.Fatalf("legacy save lost: %v %v %v", save, found, err)
			}
		})
	}
}

func TestSQLiteEnvironmentRejectsUnrelatedFile(t *testing.T) {
	path := filepath.Join(t.TempDir(), "other.db")
	db, err := sql.Open("sqlite", path)
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	if _, err := db.Exec("CREATE TABLE unrelated(id INTEGER)"); err != nil {
		t.Fatal(err)
	}
	if s, err := OpenBFFSQLite(path, true, "development"); err == nil {
		s.Close()
		t.Fatal("unrelated database accepted")
	}
	var count, marker int
	if err := db.QueryRow("SELECT COUNT(*) FROM sqlite_schema").Scan(&count); err != nil {
		t.Fatal(err)
	}
	if err := db.QueryRow("PRAGMA application_id").Scan(&marker); err != nil {
		t.Fatal(err)
	}
	if count != 1 || marker != 0 {
		t.Fatal("rejected file was modified")
	}
}

func TestSQLiteEnvironmentConcurrentFirstOpen(t *testing.T) {
	path := filepath.Join(t.TempDir(), "shared.db")
	start := make(chan struct{})
	result := make(chan int, 2)
	for i := range 2 {
		go func() {
			<-start
			s, err := OpenBFFSQLite(path, i == 1, "")
			if err != nil {
				result <- -1
				return
			}
			s.Close()
			result <- i
		}()
	}
	close(start)
	first, second := <-result, <-result
	if first >= 0 && second >= 0 {
		t.Fatal("both modes admitted")
	}
	// SQLite can report busy on both opens. Once unlocked only one mode may persist.
	admitted := 0
	for i := range 2 {
		s, err := OpenBFFSQLite(path, i == 1, "")
		if err != nil {
			continue
		}
		s.Close()
		admitted++
		if (first >= 0 && first != i) || (second >= 0 && second != i) {
			t.Fatal("original environment changed after restart")
		}
	}
	if admitted != 1 {
		t.Fatalf("admitted %d modes after restart", admitted)
	}
}
