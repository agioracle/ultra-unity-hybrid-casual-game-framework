package main

import (
	"log"
	"net/http"
	"os"
	"strings"
	"time"

	"github.com/hcgf/hcgf-bff/internal/httpapi"
	"github.com/hcgf/hcgf-bff/internal/store"
)

func main() {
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
		sqlStore, err := store.NewSQLiteStore(sqlitePath)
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

	router := httpapi.NewRouterWithConfig(repo, httpapi.RouterConfig{
		WebhookSecret:        secret,
		AllowInsecureDevAuth: allowDevAuth,
	})
	bindHost := os.Getenv("HCGF_BIND_HOST")
	srv := &http.Server{
		Addr:              bindHost + ":" + port,
		Handler:           router,
		ReadHeaderTimeout: 5 * time.Second,
		ReadTimeout:       15 * time.Second,
		WriteTimeout:      15 * time.Second,
		IdleTimeout:       60 * time.Second,
	}
	log.Printf("HCGF Standard Go+Gin BFF listening on %s:%s", bindHost, port)
	if err := srv.ListenAndServe(); err != nil {
		log.Fatal(err)
	}
}
