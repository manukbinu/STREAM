#!/usr/bin/env bash
# One-time local database setup (safe to repeat). It:
#   1. creates the roles, the databases mainDB and activitylog, their schemas and grants, and the same for the *_test databases
#      (scripts/db/bootstrap.sql, idempotent, never drops anything),
#   2. generates fresh random passwords for the five roles and a fresh internal API key for the Audit service,
#   3. stores all of them in dotnet user-secrets (outside the repository) so the services and the migrator can find them.
#
# Re-running it rotates the passwords and the key: restart the services afterwards.
# Local PostgreSQL trusts localhost connections, so the passwords are not checked here; they matter once the server enforces
# scram-sha-256, which a production server must.
#
# Needs a PostgreSQL superuser. By default that is your own login over the local socket; use PGUSER/PGHOST/PGPORT to change it.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

for tool in psql openssl dotnet; do
  command -v "$tool" >/dev/null || { echo "'$tool' was not found on the PATH." >&2; exit 1; }
done

if ! pg_isready -q; then
  echo "PostgreSQL is not accepting connections. Start it with:  brew services start postgresql@17" >&2
  exit 1
fi

secret() { openssl rand -hex 16; }

MAIN_OWNER_PW="$(secret)"
IDENTITY_APP_PW="$(secret)"
ADMINISTRATION_APP_PW="$(secret)"
ACTIVITY_OWNER_PW="$(secret)"
ACTIVITY_APP_PW="$(secret)"
AUDIT_INTERNAL_KEY="$(openssl rand -hex 24)"   # 48 characters; the services require at least 32

echo "Creating roles, databases, schemas and grants..."
for suffix in "" "_test"; do
  psql -d postgres -X -q -v ON_ERROR_STOP=1 \
    -v main_db="mainDB${suffix}" -v activity_db="activitylog${suffix}" \
    -v main_owner_pw="$MAIN_OWNER_PW" -v identity_app_pw="$IDENTITY_APP_PW" -v administration_app_pw="$ADMINISTRATION_APP_PW" \
    -v activity_owner_pw="$ACTIVITY_OWNER_PW" -v activity_app_pw="$ACTIVITY_APP_PW" \
    -f "$ROOT/scripts/db/bootstrap.sql" | grep -v '^$' || true
done

HOST="${PGHOST:-localhost}"
case "$HOST" in /*) HOST=localhost ;; esac   # a socket directory in PGHOST is not a TCP host name
PORT="${PGPORT:-5432}"
connection() { echo "Host=${HOST};Port=${PORT};Database=$1;Username=$2;Password=$3"; }

set_secret() { dotnet user-secrets set "$2" "$3" --project "$ROOT/$1" >/dev/null; }

IDENTITY_API="CompanyERP/Services/IdentityService/Identity.API/CompanyERP.Identity.API.csproj"
ADMINISTRATION_API="CompanyERP/Services/AdministrationService/Administration.API/CompanyERP.Administration.API.csproj"
AUDIT_API="CompanyERP/Services/AuditService/Audit.API/CompanyERP.Audit.API.csproj"
MIGRATOR="CompanyERP/Tools/CompanyERP.DbMigrator/CompanyERP.DbMigrator.csproj"

echo "Storing connection strings and keys in user-secrets..."
set_secret "$IDENTITY_API" "ConnectionStrings:Identity" "$(connection mainDB erp_identity_app "$IDENTITY_APP_PW")"
set_secret "$IDENTITY_API" "Outbox:Destinations:audit:ApiKey" "$AUDIT_INTERNAL_KEY"

set_secret "$ADMINISTRATION_API" "ConnectionStrings:Administration" "$(connection mainDB erp_administration_app "$ADMINISTRATION_APP_PW")"
set_secret "$ADMINISTRATION_API" "Outbox:Destinations:audit:ApiKey" "$AUDIT_INTERNAL_KEY"

set_secret "$AUDIT_API" "ConnectionStrings:Audit" "$(connection activitylog erp_activity_app "$ACTIVITY_APP_PW")"
set_secret "$AUDIT_API" "Internal:ApiKeys:0" "$AUDIT_INTERNAL_KEY"

set_secret "$MIGRATOR" "ConnectionStrings:MainOwner" "$(connection mainDB erp_main_owner "$MAIN_OWNER_PW")"
set_secret "$MIGRATOR" "ConnectionStrings:ActivityOwner" "$(connection activitylog erp_activity_owner "$ACTIVITY_OWNER_PW")"

echo
echo "Done. Next: scripts/db/migrate.sh   (creates the tables), then restart the services."
