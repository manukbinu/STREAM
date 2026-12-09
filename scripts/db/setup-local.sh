#!/usr/bin/env bash
# One-time local database setup (safe to repeat). It:
#   1. creates the roles, the databases mainDB and activitylog, their schemas and grants, and the same for the *_test databases
#      (scripts/db/bootstrap.sql, idempotent, never drops anything),
#   2. generates fresh random passwords for the five roles, the internal API keys of the Audit, Identity and Administration services, and the key Identity
#      signs access tokens with (an ECDSA P-256 private key),
#   3. stores all of them in dotnet user-secrets (outside the repository) so the services and the migrator can find them,
#   4. on the first run only, generates the password of the initial administrator and shows it once (the account must change it at first
#      sign-in; later runs leave it alone, because the account already exists).
#
# Re-running it rotates the passwords, the keys and the signing key (everyone is signed out): restart the services afterwards.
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
IDENTITY_INTERNAL_KEY="$(openssl rand -hex 24)"
ADMINISTRATION_INTERNAL_KEY="$(openssl rand -hex 24)"
JWT_SIGNING_KEY="$(openssl ecparam -name prime256v1 -genkey -noout)"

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
# Administration tells Identity about every change of a company or branch: the key is the one Identity accepts on its internal port (set below).
set_secret "$ADMINISTRATION_API" "Outbox:Destinations:identity:ApiKey" "$IDENTITY_INTERNAL_KEY"
# ... and has an internal port of its own, which only the internal endpoint that republishes companies and branches uses.
set_secret "$ADMINISTRATION_API" "Internal:ApiKeys:0" "$ADMINISTRATION_INTERNAL_KEY"

set_secret "$AUDIT_API" "ConnectionStrings:Audit" "$(connection activitylog erp_activity_app "$ACTIVITY_APP_PW")"
set_secret "$AUDIT_API" "Internal:ApiKeys:0" "$AUDIT_INTERNAL_KEY"

# Identity signs access tokens and serves its public keys and security snapshots to the other services on its internal port.
set_secret "$IDENTITY_API" "Jwt:SigningKeys:0:PrivateKeyPem" "$JWT_SIGNING_KEY"
set_secret "$IDENTITY_API" "Internal:ApiKeys:0" "$IDENTITY_INTERNAL_KEY"
set_secret "$ADMINISTRATION_API" "Identity:InternalApiKey" "$IDENTITY_INTERNAL_KEY"
set_secret "$AUDIT_API" "Identity:InternalApiKey" "$IDENTITY_INTERNAL_KEY"

set_secret "$MIGRATOR" "ConnectionStrings:MainOwner" "$(connection mainDB erp_main_owner "$MAIN_OWNER_PW")"
set_secret "$MIGRATOR" "ConnectionStrings:ActivityOwner" "$(connection activitylog erp_activity_owner "$ACTIVITY_OWNER_PW")"

# The initial administrator's password is generated only once: the account is created with it by the first migration and must change it at
# first sign-in. Re-running this script must not replace a value that is already in use.
if dotnet user-secrets list --project "$ROOT/$MIGRATOR" 2>/dev/null | grep -q '^Bootstrap:AdminPassword'; then
  ADMIN_PASSWORD_NOTE="The initial administrator's password is unchanged (it is in the DbMigrator's user-secrets, key Bootstrap:AdminPassword)."
else
  BOOTSTRAP_ADMIN_PW="$(openssl rand -base64 24 | tr -d '/+=' | cut -c1-18)"
  set_secret "$MIGRATOR" "Bootstrap:AdminPassword" "$BOOTSTRAP_ADMIN_PW"
  ADMIN_PASSWORD_NOTE="Initial administrator  username: admin   password: $BOOTSTRAP_ADMIN_PW
  (shown once; it is also in the DbMigrator's user-secrets as Bootstrap:AdminPassword; the account must change it at first sign-in)"
fi

echo
echo "$ADMIN_PASSWORD_NOTE"
echo
echo "Done. Next: scripts/db/migrate.sh   (creates the tables and the administrator), then restart the services."
