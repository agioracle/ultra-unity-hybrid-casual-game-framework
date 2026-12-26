package main

import (
	"crypto/x509"
	"encoding/pem"
	"io"
	"net"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"testing"
	"time"
)

func TestBffTLS(t *testing.T) {
	if cfg, err := serverTLS("", ""); err != nil || cfg != nil {
		t.Fatal("plain mode")
	}
	for _, pair := range [][2]string{{"missing", ""}, {"", "missing"}, {"missing", "missing"}} {
		if _, err := serverTLS(pair[0], pair[1]); err == nil {
			t.Fatal("invalid TLS inputs fell back to HTTP")
		}
	}
	// Use the Go HTTP test server's disposable fixture. Trust is confined to its client.
	fixture := httptest.NewTLSServer(nil)
	defer fixture.Close()
	leaf := fixture.TLS.Certificates[0]
	der, err := x509.MarshalPKCS8PrivateKey(leaf.PrivateKey)
	if err != nil {
		t.Fatal(err)
	}
	write := func(name, kind string, data []byte) string {
		file := filepath.Join(t.TempDir(), name)
		if err := os.WriteFile(file, pem.EncodeToMemory(&pem.Block{Type: kind, Bytes: data}), 0600); err != nil {
			t.Fatal(err)
		}
		return file
	}
	cfg, err := serverTLS(write("cert.pem", "CERTIFICATE", leaf.Certificate[0]), write("key.pem", "PRIVATE KEY", der))
	if err != nil {
		t.Fatal(err)
	}
	ln, err := net.Listen("tcp", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	srv := &http.Server{TLSConfig: cfg, Handler: http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.TLS == nil {
			t.Error("unexpected plaintext")
		}
		io.WriteString(w, "ok")
	})}
	defer srv.Close()
	go serve(srv, ln)
	client := fixture.Client()
	client.Timeout = 3 * time.Second
	res, err := client.Get("https://" + ln.Addr().String())
	if err != nil {
		t.Fatal(err)
	}
	defer res.Body.Close()
	if res.StatusCode != 200 || res.TLS == nil || len(res.TLS.VerifiedChains) == 0 {
		t.Fatal("unverified HTTPS response")
	}
	plain, err := client.Get("http://" + ln.Addr().String())
	if err == nil {
		defer plain.Body.Close()
		if plain.StatusCode == 200 {
			t.Fatal("plaintext accepted on TLS port")
		}
	}
}
