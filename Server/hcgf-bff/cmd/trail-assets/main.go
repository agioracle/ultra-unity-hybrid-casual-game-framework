// Command trail-assets serves only the sample bundle output on a random loopback port.
// It is a separate process from the BFF. Bundle requests fail on the primary route.
package main

import (
	"bytes"
	"fmt"
	"log"
	"net"
	"net/http"
	"os"
	"path/filepath"
	"regexp"
	"strings"
	"time"
)

var allowed = regexp.MustCompile(`^(OrbitTrailDemo(\.version|_[a-f0-9]{32}\.(bytes|hash))|assets_game_(resources_orbittrailmarker|scenes_orbittrail)_[a-f0-9]{32}\.bundle)$`)

func readPackage(dir string) (map[string][]byte, error) {
	entries, err := os.ReadDir(dir)
	if err != nil {
		return nil, err
	}
	files := map[string][]byte{}
	for _, entry := range entries {
		name := entry.Name()
		if !allowed.MatchString(name) || !entry.Type().IsRegular() {
			continue
		}
		data, err := os.ReadFile(filepath.Join(dir, name))
		if err != nil {
			return nil, err
		}
		if len(data) == 0 {
			return nil, fmt.Errorf("empty file %q", name)
		}
		files[name] = data
	}
	if len(files) != 5 || files["OrbitTrailDemo.version"] == nil {
		return nil, fmt.Errorf("expected version, manifest, hash and two bundles, got %d files", len(files))
	}
	return files, nil
}

func handler(files map[string][]byte, outageFile string) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.Method != http.MethodGet {
			w.WriteHeader(http.StatusMethodNotAllowed)
			return
		}
		side, name, ok := strings.Cut(strings.TrimPrefix(r.URL.Path, "/"), "/")
		data, found := files[name]
		if !ok || (side != "primary" && side != "backup") || !found {
			http.NotFound(w, r)
			return
		}
		w.Header().Set("Cache-Control", "no-store")
		if strings.HasSuffix(name, ".bundle") {
			_, err := os.Stat(outageFile)
			if side == "primary" || !os.IsNotExist(err) {
				log.Printf("%s 503 %s", side, name)
				http.Error(w, "intentional Trail bundle outage", http.StatusServiceUnavailable)
				return
			}
		}
		w.Header().Set("Content-Type", "application/octet-stream")
		log.Printf("%s serve %s bytes=%d", side, name, len(data))
		http.ServeContent(w, r, name, time.Time{}, bytes.NewReader(data))
	})
}

func main() {
	if len(os.Args) != 2 {
		log.Fatal("usage: trail-assets <OrbitTrailDemo folder>")
	}
	files, err := readPackage(os.Args[1])
	if err != nil {
		log.Fatal(err)
	}
	listener, err := net.Listen("tcp4", "127.0.0.1:0")
	if err != nil {
		log.Fatal(err)
	}
	log.Printf("listening on %s", listener.Addr())
	server := http.Server{Handler: handler(files, filepath.Join(os.Args[1], "backup.offline")), ReadHeaderTimeout: 5 * time.Second, IdleTimeout: 10 * time.Second}
	log.Fatal(server.Serve(listener))
}
