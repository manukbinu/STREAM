#!/usr/bin/env bash
# Stops everything started by scripts/dev/run-all.sh.
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
PID_DIR="$ROOT/.run/pids"

if [[ ! -d "$PID_DIR" ]] || ! compgen -G "$PID_DIR/*.pid" >/dev/null; then
  echo "Nothing to stop."
  exit 0
fi

for pid_file in "$PID_DIR"/*.pid; do
  name="$(basename "$pid_file" .pid)"
  pid="$(cat "$pid_file")"

  if kill -0 "$pid" 2>/dev/null; then
    # Stop the process and anything it started (ng serve spawns workers).
    pkill -TERM -P "$pid" 2>/dev/null || true
    kill -TERM "$pid" 2>/dev/null || true
    echo "stopped $name (pid $pid)"
  else
    echo "$name was not running"
  fi

  rm -f "$pid_file"
done
