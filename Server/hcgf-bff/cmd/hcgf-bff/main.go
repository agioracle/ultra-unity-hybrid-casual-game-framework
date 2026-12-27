package main

import (
	"crypto/tls"
	"errors"
	"log"
	"net"
	"net/http"
	"os"
	"strconv"
	"strings"
	"time"

	"github.com/hcgf/hcgf-bff/internal/httpapi"
	"github.com/hcgf/hcgf-bff/internal/store"
)

func serverTLS(cert, key string) (*tls.Config, error) {
	if cert == "" && key == "" {
		return nil, nil
	}
	if cert == "" || key == "" {
		return nil, errors.New("set both HCGF_TLS_CERT_FILE and HCGF_TLS_KEY_FILE")
	}
	pair, err := tls.LoadX509KeyPair(cert, key)
	if err != nil {
		return nil, err
	}
	return &tls.Config{MinVersion: tls.VersionTLS12, Certificates: []tls.Certificate{pair}}, nil
}

func serve(srv *http.Server, listener net.Listener) error {
	if srv.TLSConfig != nil {
		return srv.ServeTLS(listener, "", "")
	}
	return srv.Serve(listener)
}

func main() {
	transport, err := serverTLS(os.Getenv("HCGF_TLS_CERT_FILE"), os.Getenv("HCGF_TLS_KEY_FILE"))
	if err != nil {
		log.Fatalf("cannot configure BFF TLS: %v", err)
	}
	if transport != nil {
		log.Print("BFF HTTPS enabled")
	}
	port := os.Getenv("PORT")
	if port == "" {
		port = "8080"
	}
	secret := os.Getenv("HCGF_WEBHOOK_SECRET")
	sqlitePath := os.Getenv("HCGF_SQLITE_PATH")
	catalogPath := strings.TrimSpace(os.Getenv("HCGF_CATALOG_PATH"))
	allowDevAuth := strings.EqualFold(os.Getenv("HCGF_ALLOW_INSECURE_DEV_AUTH"), "true")

	if secret == "" {
		log.Printf("WARNING: HCGF_WEBHOOK_SECRET is unset; webhook & refund endpoints fail closed (403)")
	}
	if !allowDevAuth {
		log.Printf("HCGF BFF auth mode: production fail-closed (set HCGF_ALLOW_INSECURE_DEV_AUTH=true for local dev)")
	}

	var repo store.Repository
	if sqlitePath != "" {
		sqlStore, err := store.OpenBFFSQLite(sqlitePath, allowDevAuth, os.Getenv("HCGF_ADOPT_LEGACY_SQLITE"))
		if err != nil {
			log.Fatalf("failed to open sqlite store %q: %v", sqlitePath, err)
		}
		defer func() { _ = sqlStore.Close() }()
		repo = sqlStore
		log.Printf("HCGF Standard Go+Gin BFF using SQLite persistence at %s", sqlitePath)
	} else {
		memStore := store.NewMemoryStore()
		defer func() { _ = memStore.Close() }()
		repo = memStore
		log.Printf("HCGF Standard Go+Gin BFF using in-memory SQLite store (set HCGF_SQLITE_PATH for durable file)")
	}

	if catalogPath != "" {
		items, err := store.LoadCatalogFromFile(catalogPath)
		if err != nil {
			log.Fatalf("failed to load product catalog from %q: %v", catalogPath, err)
		}
		if err := repo.SetCatalog(items); err != nil {
			log.Fatalf("failed to apply product catalog from %q: %v", catalogPath, err)
		}
		log.Printf("HCGF BFF loaded %d catalog product(s) from %s", len(items), catalogPath)
	}

	var meteorInterval int
	if raw := os.Getenv("HCGF_DEV_METEOR_INTERVAL"); allowDevAuth && raw != "" {
		n, err := strconv.Atoi(raw)
		if err != nil || n < 2 || n > 6 {
			log.Fatal("HCGF_DEV_METEOR_INTERVAL must be an integer from 2 to 6")
		}
		meteorInterval = n
	}
	router := httpapi.NewRouterWithConfig(repo, httpapi.RouterConfig{
		WebhookSecret:        secret,
		AllowInsecureDevAuth: allowDevAuth,
		DevMeteorInterval:    meteorInterval,
	})
	bindHost := os.Getenv("HCGF_BIND_HOST")
	if allowDevAuth && bindHost == "" {
		bindHost = "127.0.0.1"
	}
	srv := &http.Server{
		TLSConfig:         transport,
		Addr:              bindHost + ":" + port,
		Handler:           router,
		ReadHeaderTimeout: 5 * time.Second,
		ReadTimeout:       15 * time.Second,
		WriteTimeout:      15 * time.Second,
		IdleTimeout:       60 * time.Second,
	}
	listener, err := net.Listen("tcp", srv.Addr)
	if err != nil {
		log.Fatal(err)
	}
	log.Printf("HCGF Standard Go+Gin BFF listening on %s", listener.Addr())
	if err := serve(srv, listener); err != nil {
		log.Fatal(err)
	}
}
