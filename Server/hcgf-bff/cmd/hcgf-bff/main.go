package main

import (
	"log"
	"os"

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
		repo = store.NewMemoryStore()
		log.Printf("HCGF Standard Go+Gin BFF using in-memory store (set HCGF_SQLITE_PATH for durable SQLite)")
	}

	router := httpapi.NewRouter(repo, secret)
	log.Printf("HCGF Standard Go+Gin BFF listening on :%s", port)
	if err := router.Run(":" + port); err != nil {
		log.Fatal(err)
	}
}
