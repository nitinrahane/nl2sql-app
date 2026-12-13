#!/usr/bin/env bash
# One-command local demo for DataLens AI (macOS / Linux).
# From repo root:
#   export ANTHROPIC_API_KEY='sk-ant-...'
#   ./scripts/run-local-demo.sh
#
# If your portfolio still owns 5173, use:
#   UI_PORT=5174 ./scripts/run-local-demo.sh
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

UI_PORT="${UI_PORT:-5173}"
API_PORT="${API_PORT:-5001}"

if [[ -z "${ANTHROPIC_API_KEY:-}" ]]; then
  echo "ERROR: export ANTHROPIC_API_KEY first (same Anthropic key used in Cursor Cloud secrets)."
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

  createuser -s datalens 2>/dev/null || true
  psql -d postgres -v ON_ERROR_STOP=0 -c "ALTER USER datalens WITH PASSWORD 'datalens';" 2>/dev/null || true
  createdb -O datalens datalens_demo 2>/dev/null || true

  if PGPASSWORD=datalens psql -h 127.0.0.1 -U datalens -d datalens_demo -c 'SELECT 1' >/dev/null 2>&1; then
    PGPASSWORD=datalens psql -h 127.0.0.1 -U datalens -d datalens_demo \
      -f "$ROOT/scripts/seed-demo-postgres.sql" >/dev/null
    echo "    Seeded datalens_demo"
  else
    echo "    WARN: could not connect as datalens@127.0.0.1 — add a connection in the UI later."
  fi
else
  echo "    WARN: psql not found — skip DB seed; add your own connection in the UI."
fi

echo "==> npm install"
(cd "$ROOT/client" && npm install)

cleanup() {
  echo ""
  echo "Stopping demo processes..."
  [[ -n "${API_PID:-}" ]] && kill "$API_PID" 2>/dev/null || true
  [[ -n "${WEB_PID:-}" ]] && kill "$WEB_PID" 2>/dev/null || true
}
trap cleanup EXIT INT TERM

echo "==> Starting API on :$API_PORT"
(
  cd "$ROOT/Api"
  Anthropic__ApiKey="$ANTHROPIC_API_KEY" \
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

curl -sf -X POST "http://127.0.0.1:$API_PORT/api/DatabaseConfig" \
  -H 'Content-Type: application/json' \
  -d '{"name":"Demo Postgres","type":1,"connectionString":"Host=127.0.0.1;Port=5432;Database=datalens_demo;Username=datalens;Password=datalens"}' \
  >/dev/null 2>&1 || true

echo "==> Starting UI on :$UI_PORT"
(
  cd "$ROOT/client"
  npm run dev -- --host 127.0.0.1 --port "$UI_PORT" --strictPort
) &
WEB_PID=$!

echo ""
echo "============================================"
echo " DataLens demo is starting"
echo " UI:  http://localhost:$UI_PORT"
echo " API: http://localhost:$API_PORT"
echo " Open THAT URL (not an old portfolio tab)."
echo " If portfolio still wins 5173: UI_PORT=5174 ./scripts/run-local-demo.sh"
echo " Press Ctrl+C to stop both."
echo "============================================"
echo ""

wait
