package migrations

import "embed"

// Files embeds standalone sequential *.sql migration scripts (0001_init.sql, ...)
// as the single schema source of truth for SQLiteStore.
//
//go:embed *.sql
var Files embed.FS
