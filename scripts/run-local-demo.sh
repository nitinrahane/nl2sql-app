#!/usr/bin/env bash
# One-command local demo for DataLens AI (macOS / Linux).
# From repo root:
#   export ANTHROPIC_API_KEY='sk-ant-...'
#   ./scripts/run-local-demo.sh
#
# Clerk is optional in local Development. When these are unset, auth is bypassed:
#   export CLERK_AUTHORITY='https://your-app.clerk.accounts.dev'
#   export CLERK_AUTHORIZED_PARTY='http://localhost:5173'
#   export VITE_CLERK_PUBLISHABLE_KEY='pk_test_...'
#
# If your portfolio still owns 5173, use:
#   UI_PORT=5174 ./scripts/run-local-demo.sh
# When Clerk is enabled on that port, also set:
#   CLERK_AUTHORIZED_PARTY=http://localhost:5174
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

UI_PORT="${UI_PORT:-5173}"
API_PORT="${API_PORT:-5001}"

if [[ -z "${ANTHROPIC_API_KEY:-}" ]]; then
  echo "ERROR: export ANTHROPIC_API_KEY first (same Anthropic key used in Cursor Cloud secrets)."
  exit 1
fi

CLERK_READY=0
if [[ -n "${CLERK_AUTHORITY:-}" && -n "${CLERK_AUTHORIZED_PARTY:-}" && -n "${VITE_CLERK_PUBLISHABLE_KEY:-}" ]]; then
  CLERK_READY=1
elif [[ -n "${CLERK_AUTHORITY:-}" || -n "${CLERK_AUTHORIZED_PARTY:-}" || -n "${VITE_CLERK_PUBLISHABLE_KEY:-}" ]]; then
  echo "ERROR: set CLERK_AUTHORITY, CLERK_AUTHORIZED_PARTY, and VITE_CLERK_PUBLISHABLE_KEY together, or leave all three unset for the temporary local auth bypass."
  exit 1
else
  echo "WARN: Clerk is not configured. Local Development will temporarily skip authentication."
fi

# client/src/services/api.ts hardcodes http://localhost:5001/api
if [[ "$API_PORT" != "5001" ]]; then
  echo "ERROR: API_PORT must be 5001. The frontend always calls http://localhost:5001/api."
  exit 1
fi

if [[ "$UI_PORT" == "$API_PORT" ]]; then
  echo "ERROR: UI_PORT and API_PORT must be different (got $UI_PORT)."
  exit 1
fi

free_port() {
  local port="$1"
  local pids
  pids="$(lsof -tiTCP:"$port" -sTCP:LISTEN 2>/dev/null || true)"
  if [[ -n "$pids" ]]; then
    echo "Freeing port $port (PIDs: $pids)..."
    # shellcheck disable=SC2086
    kill $pids 2>/dev/null || true
    sleep 1
    pids="$(lsof -tiTCP:"$port" -sTCP:LISTEN 2>/dev/null || true)"
    if [[ -n "$pids" ]]; then
      # shellcheck disable=SC2086
      kill -9 $pids 2>/dev/null || true
    fi
  fi
}

admin_psql() {
  if psql -d postgres -v ON_ERROR_STOP=1 "$@" >/dev/null 2>&1; then
    return 0
  fi
  sudo -u postgres psql -d postgres -v ON_ERROR_STOP=1 "$@"
}

admin_psql_query() {
  if psql -d postgres -tAc "$1" 2>/dev/null; then
    return 0
  fi
  sudo -u postgres psql -d postgres -tAc "$1"
}

echo "==> Freeing ports $UI_PORT and $API_PORT (stops portfolio/Vite/old API if present)"
free_port "$UI_PORT"
free_port "$API_PORT"

if ! command -v dotnet >/dev/null; then
  echo "ERROR: .NET SDK not found. Install .NET 10 SDK."
  exit 1
fi
if ! command -v npm >/dev/null; then
  echo "ERROR: npm not found. Install Node.js 18+."
  exit 1
fi

echo "==> Ensuring demo Postgres (best-effort)"
if command -v psql >/dev/null; then
  if command -v brew >/dev/null; then
    brew services start postgresql@16 2>/dev/null || brew services start postgresql 2>/dev/null || true
  else
    sudo service postgresql start 2>/dev/null || true
  fi

  ROLE_EXISTS="$(admin_psql_query "SELECT 1 FROM pg_roles WHERE rolname = 'datalens'" || true)"
  if [[ "$ROLE_EXISTS" != "1" ]]; then
    if admin_psql -c "CREATE ROLE datalens LOGIN NOSUPERUSER PASSWORD 'datalens';"; then
      echo "    Created role datalens (NOSUPERUSER)"
    else
      echo "    WARN: could not create role datalens"
    fi
  else
    # Demote if an earlier demo created this role as a superuser. Do not change an existing password.
    admin_psql -c "ALTER ROLE datalens WITH NOSUPERUSER;" || true
    echo "    Role datalens already exists; left its password unchanged and ensured NOSUPERUSER"
  fi

  DB_EXISTS="$(admin_psql_query "SELECT 1 FROM pg_database WHERE datname = 'datalens_demo'" || true)"
  if [[ "$DB_EXISTS" != "1" ]]; then
    admin_psql -c "CREATE DATABASE datalens_demo OWNER datalens;" || true
  fi
  admin_psql -c "GRANT ALL PRIVILEGES ON DATABASE datalens_demo TO datalens;" || true

  if PGPASSWORD=datalens psql -h 127.0.0.1 -U datalens -d datalens_demo -c 'SELECT 1' >/dev/null 2>&1; then
    # Drop + recreate demo tables only. Manual rows in datalens_demo are removed.
    PGPASSWORD=datalens psql -h 127.0.0.1 -U datalens -d datalens_demo \
      -v ON_ERROR_STOP=1 -f "$ROOT/scripts/seed-demo-postgres.sql" >/dev/null
    echo "    Reset and seeded datalens_demo (demo tables only)"
  else
    echo "    WARN: could not connect as datalens@127.0.0.1 — add a connection in the UI later."
  fi
else
  echo "    WARN: psql not found — skip DB seed; add your own connection in the UI."
fi

echo "==> npm install"
(cd "$ROOT/client" && npm install)

API_PID=""
WEB_PID=""

cleanup() {
  echo ""
  echo "Stopping demo processes..."
  [[ -n "${API_PID}" ]] && kill "$API_PID" 2>/dev/null || true
  [[ -n "${WEB_PID}" ]] && kill "$WEB_PID" 2>/dev/null || true
}
trap cleanup EXIT INT TERM

echo "==> Starting API on :$API_PORT"
(
  cd "$ROOT/Api"
  Anthropic__ApiKey="$ANTHROPIC_API_KEY" \
    Clerk__Authority="${CLERK_AUTHORITY:-}" \
    Clerk__AuthorizedParties__0="${CLERK_AUTHORIZED_PARTY:-}" \
    ASPNETCORE_ENVIRONMENT=Development \
    ASPNETCORE_URLS="http://localhost:$API_PORT" \
    dotnet run --launch-profile http
) &
API_PID=$!

echo "    Waiting for API health..."
for i in $(seq 1 90); do
  if curl -sf "http://127.0.0.1:$API_PORT/api/Health" >/dev/null 2>&1; then
    echo "    API is up"
    break
  fi
  if ! kill -0 "$API_PID" 2>/dev/null; then
    echo "ERROR: API process exited early. Check Anthropic key / .NET 10 / build errors."
    exit 1
  fi
  sleep 1
  if [[ "$i" -eq 90 ]]; then
    echo "ERROR: API did not become healthy on :$API_PORT"
    exit 1
  fi
done

if [[ "$CLERK_READY" -eq 0 ]]; then
  curl -sf -X POST "http://127.0.0.1:$API_PORT/api/DatabaseConfig" \
    -H 'Content-Type: application/json' \
    -d '{"name":"Demo Postgres","type":1,"connectionString":"Host=127.0.0.1;Port=5432;Database=datalens_demo;Username=datalens;Password=datalens"}' \
    >/dev/null 2>&1 || true
  echo "    Registered Demo Postgres for the local auth bypass"
else
  echo "    Sign in with Clerk, then add Demo Postgres:"
  echo "    Host=127.0.0.1;Port=5432;Database=datalens_demo;Username=datalens;Password=datalens"
fi

echo "==> Starting UI on :$UI_PORT"
(
  cd "$ROOT/client"
  if [[ "$CLERK_READY" -eq 1 ]]; then
    export VITE_CLERK_PUBLISHABLE_KEY
  else
    unset VITE_CLERK_PUBLISHABLE_KEY
  fi
  npm run dev -- --host 127.0.0.1 --port "$UI_PORT" --strictPort
) &
WEB_PID=$!

sleep 2
if ! kill -0 "$WEB_PID" 2>/dev/null; then
  echo "ERROR: UI process exited early. Is port $UI_PORT still in use?"
  exit 1
fi

echo ""
echo "============================================"
echo " DataLens demo is starting"
echo " UI:  http://localhost:$UI_PORT"
echo " API: http://localhost:$API_PORT"
echo " Open THAT URL (not an old portfolio tab)."
echo " If portfolio still wins 5173: UI_PORT=5174 ./scripts/run-local-demo.sh"
echo " With Clerk on 5174, also set CLERK_AUTHORIZED_PARTY=http://localhost:5174"
echo " Press Ctrl+C to stop both."
echo "============================================"
echo ""

# Exit if either service dies, then stop the other via the EXIT trap.
while true; do
  if ! kill -0 "$API_PID" 2>/dev/null; then
    wait "$API_PID" || true
    echo "ERROR: API process exited."
    exit 1
  fi
  if ! kill -0 "$WEB_PID" 2>/dev/null; then
    wait "$WEB_PID" || true
    echo "ERROR: UI process exited."
    exit 1
  fi
  sleep 1
done
