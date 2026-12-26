package main

import (
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestTrailFallback(t *testing.T) {
	d := t.TempDir()
	hash := strings.Repeat("a", 32)
	marker := "assets_game_resources_orbittrailmarker_" + hash + ".bundle"
	for _, name := range []string{"OrbitTrailDemo.version", "OrbitTrailDemo_" + hash + ".hash", "OrbitTrailDemo_" + hash + ".bytes", marker, "assets_game_scenes_orbittrail_" + hash + ".bundle", "other.txt"} {
		if err := os.WriteFile(filepath.Join(d, name), []byte("ok"), 0600); err != nil {
			t.Fatal(err)
		}
	}
	f, err := readPackage(d)
	if err != nil {
		t.Fatal(err)
	}
	flag := filepath.Join(d, "backup.offline")
	h := handler(f, flag)
	if err := os.WriteFile(flag, nil, 0600); err != nil {
		t.Fatal(err)
	}
	for _, side := range []string{"primary", "backup"} {
		w := httptest.NewRecorder()
		h.ServeHTTP(w, httptest.NewRequest(http.MethodGet, "/"+side+"/"+marker, nil))
		if w.Code != 503 {
			t.Fatalf("%s outage got %d", side, w.Code)
		}
	}
	if err := os.Remove(flag); err != nil {
		t.Fatal(err)
	}
	for path, want := range map[string]int{"/primary/" + marker: 503, "/backup/" + marker: 200, "/primary/OrbitTrailDemo.version?x=1": 200, "/other/" + marker: 404, "/backup/other.txt": 404, "/backup/../other.txt": 404} {
		w := httptest.NewRecorder()
		h.ServeHTTP(w, httptest.NewRequest(http.MethodGet, path, nil))
		if w.Code != want || want == 200 && w.Body.String() != "ok" {
			t.Fatalf("%s got %d", path, w.Code)
		}
	}
}
