#!/usr/bin/env bash
# Checks that PostgreSQL is up and set up, builds the backend, applies any pending migrations, then starts the gateway, the three
# services and the Angular dev server in the background.
# Logs: .run/logs/<name>.log   Process ids: .run/pids/<name>.pid   Stop with scripts/dev/stop-all.sh
# Option: --no-ui starts the backend only (no Angular dev server).
#
# First time on a machine:  brew services start postgresql@17  then  scripts/db/setup-local.sh
set -euo pipefail

WITH_UI=1
for arg in "$@"; do
  case "$arg" in
    --no-ui) WITH_UI=0 ;;
    *) echo "Unknown option: $arg  (the only option is --no-ui: start the backend without the Angular dev server)" >&2; exit 2 ;;
  esac
done

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
RUN_DIR="$ROOT/.run"
LOG_DIR="$RUN_DIR/logs"
PID_DIR="$RUN_DIR/pids"
SERVICES="$ROOT/CompanyERP/Services"
mkdir -p "$LOG_DIR" "$PID_DIR"

echo "Checking PostgreSQL..."
if ! pg_isready -q 2>/dev/null; then
  echo "PostgreSQL is not accepting connections. Start it with:  brew services start postgresql@17" >&2
  exit 1
fi
# The services keep their connection strings in user-secrets, written by scripts/db/setup-local.sh.
if ! dotnet user-secrets list --project "$SERVICES/IdentityService/Identity.API" 2>/dev/null | grep -q "ConnectionStrings:Identity"; then
  echo "The databases are not set up on this machine yet. Run once:  scripts/db/setup-local.sh" >&2
  exit 1
fi

echo "Building the backend..."
dotnet build "$ROOT/CompanyERP/CompanyERP.slnx" -nologo -v q

echo "Applying database migrations (safe to repeat)..."
"$ROOT/scripts/db/migrate.sh" dev

# start <name> <working directory> <command...>
start() {
  local name="$1" dir="$2"
  shift 2
  local pid_file="$PID_DIR/$name.pid"

  if [[ -f "$pid_file" ]] && kill -0 "$(cat "$pid_file")" 2>/dev/null; then
    echo "  $name is already running (pid $(cat "$pid_file"))"
    return
  fi

  # The subshell must not keep our stdout open, or anything reading this script's output (a pipe, CI) would wait for the
  # servers to exit. So only the server itself is backgrounded, with stdin, stdout and stderr all detached.
  (
    cd "$dir"
    nohup "$@" >"$LOG_DIR/$name.log" 2>&1 </dev/null &
    echo $! >"$pid_file"
  )
  echo "  started $name (pid $(cat "$pid_file"))"
}

# Run the built assembly directly (one process, so the pid we store is the real one).
dotnet_app() {
  local name="$1" dir="$2" assembly="$3"
  start "$name" "$dir" env ASPNETCORE_ENVIRONMENT=Development dotnet "bin/Debug/net10.0/$assembly.dll"
}

echo "Starting..."
dotnet_app identity       "$SERVICES/IdentityService/Identity.API"             CompanyERP.Identity.API
dotnet_app administration "$SERVICES/AdministrationService/Administration.API" CompanyERP.Administration.API
dotnet_app audit          "$SERVICES/AuditService/Audit.API"                   CompanyERP.Audit.API
dotnet_app gateway        "$ROOT/CompanyERP/Gateway/CompanyERP.Gateway"        CompanyERP.Gateway
if [[ "$WITH_UI" == 1 ]]; then
  start ui "$ROOT/company-erp-ui" ./node_modules/.bin/ng serve
fi

echo "Waiting for the platform to become healthy..."
for _ in $(seq 1 60); do
  if curl -ksf https://localhost:7100/health/ready >/dev/null 2>&1; then
    echo
    curl -ks https://localhost:7100/api/v1/system/status
    echo
    echo
    echo "Ready."
    if [[ "$WITH_UI" == 1 ]]; then
      echo "  App:      http://localhost:4200   (UI kit: http://localhost:4200/dev/ui-kit)"
    fi
    echo "  Gateway:  https://localhost:7100/api/v1/system/status"
    echo "  Swagger:  https://localhost:7101/swagger  (7102 administration, 7103 audit)"
    echo "  Sign in:  user 'admin'. Its initial password is in the migrator's user-secrets (it must be changed at first sign-in):"
    echo "            dotnet user-secrets list --project CompanyERP/Tools/CompanyERP.DbMigrator"
    echo "  Logs:     $LOG_DIR"
    exit 0
  fi
  sleep 1
done

echo "The platform did not become healthy within 60 seconds. Check the logs in $LOG_DIR" >&2
exit 1
