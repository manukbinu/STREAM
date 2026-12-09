#!/usr/bin/env bash
# Runs every automated check: .NET build and tests, then Angular lint and unit tests.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

echo "== .NET: build and test =="
(cd "$ROOT/CompanyERP" && dotnet test --solution CompanyERP.slnx --nologo)

echo
echo "== Angular: lint, lint-rule tests and unit tests =="
(cd "$ROOT/company-erp-ui" && npm run lint && npm run test:tools && npm test -- --watch=false)

echo
echo "All checks passed."
