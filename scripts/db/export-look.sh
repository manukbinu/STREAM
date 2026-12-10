#!/usr/bin/env bash
# Writes the look this installation has now (the organization's defaults and the organization's themes) into the seed file a new server starts with
# (docs/adr/0037). Run it after changing the look on the screens (Settings, Organization Defaults, or an organization theme) and commit the file.
#
#   scripts/db/export-look.sh              # reads mainDB on this machine
#   scripts/db/export-look.sh otherdb      # reads another database; PGHOST and PGUSER choose the server and the role
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
out="$root/CompanyERP/Services/AdministrationService/Administration.Infrastructure/Persistence/Seed/organization-look.json"
database="${1:-mainDB}"

sql="
SELECT json_build_object(
  'defaults', COALESCE((SELECT json_object_agg(setting_key, json_build_object('value', default_value, 'locked', is_locked))
                          FROM administration.appearance_policies WHERE NOT is_deleted), '{}'::json),
  'themes',   COALESCE((SELECT json_agg(json_build_object('name', name, 'settings', settings) ORDER BY normalized_name)
                          FROM administration.themes WHERE scope = 'organization' AND NOT is_deleted), '[]'::json));
"

mkdir -p "$(dirname "$out")"
PGHOST="${PGHOST:-localhost}" PGUSER="${PGUSER:-erp_main_owner}" psql -d "$database" -X -A -t -v ON_ERROR_STOP=1 -c "$sql" \
  | python3 -m json.tool --sort-keys > "$out.tmp"
mv "$out.tmp" "$out"

python3 - "$out" <<'PY'
import json, sys
look = json.load(open(sys.argv[1]))
print(f"Wrote {len(look['defaults'])} organization defaults and {len(look['themes'])} organization theme(s) to {sys.argv[1]}")
PY
