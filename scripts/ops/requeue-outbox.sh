#!/usr/bin/env bash
# Puts the parked events of a service's outbox back in the queue, so that they are delivered again.
#
#   scripts/ops/requeue-outbox.sh <service>          service: identity | administration
#
# An activity event (or a change of a company or branch) is PARKED when its receiver has refused it repeatedly: it is kept, never dropped, and the service's readiness
# probe says "Degraded" with the number parked, and the Activity Log screen says the source is behind. Once whatever was wrong at the receiving end has been put right
# (a bug fixed, a setting corrected), this sends them again. It does nothing else: events that are only waiting (the receiver is away) need no help, they are delivered
# when it is back.
#
# It calls POST /internal/v1/outbox/requeue on the service's INTERNAL port, which listens on this machine only and needs the service's internal API key. The key is read from
# the environment and is never printed or put in the command line of another process:
#
#   ERP_INTERNAL_API_KEY            the internal API key of that service (required). In development it is in the service's user-secrets as Internal:ApiKeys:0
#                                   (dotnet user-secrets list --project CompanyERP/Services/<Service>Service/<Service>.API); elsewhere it is the environment
#                                   variable Internal__ApiKeys__0 the service was started with.
#   ERP_<SERVICE>_INTERNAL_URL      where the internal port is, if it is not on this machine at the default port (default http://localhost:7201 for identity,
#                                   http://localhost:7202 for administration). For example ERP_IDENTITY_INTERNAL_URL=http://10.0.0.5:7201
#
# It prints how many events were put back (the answer of the service, {"requeued":N}) and exits 0; any other answer is printed to the error output and exits 1.
set -euo pipefail

usage() {
  sed -n '2,/^set -euo/p' "$0" | sed '$d' | sed 's/^# \{0,1\}//' >&2
  exit "${1:-2}"
}

[[ $# -eq 1 ]] || usage 2
case "$1" in -h | --help) usage 0 ;; esac

SERVICE="$1"
case "$SERVICE" in
  identity) DEFAULT_URL="http://localhost:7201"; URL="${ERP_IDENTITY_INTERNAL_URL:-$DEFAULT_URL}" ;;
  administration) DEFAULT_URL="http://localhost:7202"; URL="${ERP_ADMINISTRATION_INTERNAL_URL:-$DEFAULT_URL}" ;;
  audit) echo "The audit service has no outbox: it only receives events, so it has nothing parked." >&2; exit 2 ;;
  *) echo "Unknown service '$SERVICE'. Use identity or administration." >&2; exit 2 ;;
esac

if [[ -z "${ERP_INTERNAL_API_KEY:-}" ]]; then
  echo "ERP_INTERNAL_API_KEY is not set. It is the internal API key of the $SERVICE service (see the header of this script)." >&2
  exit 2
fi

command -v curl >/dev/null || { echo "'curl' was not found on the PATH." >&2; exit 1; }

BODY="$(mktemp)"
trap 'rm -f "$BODY"' EXIT

# The key goes to curl in a configuration read from standard input, not in its arguments, where every user of the machine could see it in a process list.
STATUS="$(printf 'header = "X-Internal-Api-Key: %s"\n' "$ERP_INTERNAL_API_KEY" |
  curl --silent --show-error --config - --request POST --max-time 30 --output "$BODY" --write-out '%{http_code}' "${URL%/}/internal/v1/outbox/requeue")" || {
  echo "Could not reach the $SERVICE service at ${URL%/}. Is it running, and is that its internal port?" >&2
  exit 1
}

case "$STATUS" in
  200)
    cat "$BODY"
    echo
    ;;
  401) echo "The $SERVICE service refused the key (401). Check ERP_INTERNAL_API_KEY." >&2; exit 1 ;;
  404) echo "The $SERVICE service has no such endpoint on ${URL%/} (404): this is not its internal port, or it is an older version." >&2; exit 1 ;;
  *) echo "The $SERVICE service answered $STATUS:" >&2; cat "$BODY" >&2; echo >&2; exit 1 ;;
esac
