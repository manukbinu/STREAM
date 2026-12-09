#!/usr/bin/env bash
# Applies the EF Core migrations and the idempotent seeds (the system user) with the DbMigrator, using the owner credentials that
# scripts/db/setup-local.sh stored in user-secrets.
#
#   scripts/db/migrate.sh          the development databases (mainDB, activitylog) and the test databases (*_test)
#   scripts/db/migrate.sh dev      development databases only
#   scripts/db/migrate.sh test     test databases only
#
# Production: run the DbMigrator with ConnectionStrings__MainOwner and ConnectionStrings__ActivityOwner set in its environment.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
TARGET="${1:-all}"
MIGRATOR="$ROOT/CompanyERP/Tools/CompanyERP.DbMigrator"

run() { dotnet run --project "$MIGRATOR" -- "$@"; }

case "$TARGET" in
  dev) run ;;
  test) run --test ;;
  all) run && run --test ;;
  *) echo "Usage: scripts/db/migrate.sh [dev|test|all]" >&2; exit 2 ;;
esac
