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
	st := store.NewMemoryStore()
	router := httpapi.NewRouter(st, secret)
	log.Printf("HCGF Standard Go+Gin BFF listening on :%s", port)
	if err := router.Run(":" + port); err != nil {
		log.Fatal(err)
	}
}
