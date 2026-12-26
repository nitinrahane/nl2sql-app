# DataLens AI

Natural-language database explorer. Claude discovers schema, generates read-only SQL, executes it with self-healing retries, and returns insights plus charts.

## Features

- **Agentic NL→SQL**: `POST /api/Agent/ask` runs a Claude tool-use loop (`discover_schema` → `execute_sql` → `present_results`)
- **Classic endpoints**: `/api/Query/generate`, `/execute`, `/suggest` still work
- **Multi-DB targets**: SQL Server, PostgreSQL, MySQL (user-supplied connection strings)
- **Schema explorer + charts** in the React UI
- **SQL validation**: blocks non-SELECT / dangerous keywords before execution

## Tech stack

| Layer | Stack |
|-------|--------|
| API | .NET 10, Serilog, Swagger |
| Domain | Core interfaces + Infrastructure (Dapper, EF InMemory for app metadata, Claude HTTP) |
| UI | React 19, Vite, Tailwind, Recharts, TanStack Query |

## Prerequisites

- .NET 10 SDK
- Node.js 18+
- Anthropic API key (`Anthropic__ApiKey`)
- A target database (PostgreSQL recommended for local demos)

## Quick local demo

```bash
git pull origin main
export ANTHROPIC_API_KEY='sk-ant-...'   # same key as Cursor Cloud secret ANTHROPIC_API_KEY
./scripts/run-local-demo.sh
```

Opens API on `:5001` and UI on `:5173`, frees those ports first (stops a portfolio Vite if it was bound there), and registers **Demo Postgres** in the API. When Postgres is available, the seed step **drops and recreates** the four demo tables in `datalens_demo` only, so any manual rows you added to that demo database are removed. Other databases are left alone. The demo role `datalens` is created without superuser rights, and an existing `datalens` password is not overwritten.

If your portfolio still appears, use a free UI port:

```bash
UI_PORT=5174 ./scripts/run-local-demo.sh
# then open http://localhost:5174
```

## Setup

### Backend

```bash
cd Api
Anthropic__ApiKey="$ANTHROPIC_API_KEY" ASPNETCORE_ENVIRONMENT=Development \
  dotnet run --launch-profile http
```

API listens on `http://localhost:5001`. App config/history uses **EF Core InMemory** and resets when the process stops.

### Frontend

```bash
cd client
npm install
npm run dev
```

UI: `http://localhost:5173` (calls `http://localhost:5001/api`).

### Local demo Postgres

```bash
sudo service postgresql start
# Example connection string used in Cloud demos:
# Host=127.0.0.1;Port=5432;Database=datalens_demo;Username=datalens;Password=datalens
```

Register that connection in **Settings**, then ask questions on the home page.

## Security notes

- Set `Anthropic__ApiKey` via environment or secrets — empty values fail at startup
- Generated SQL is validated as read-only before execution
- Connection strings are encrypted at rest in the in-memory store; list APIs still return decrypted values for the UI
- Rate limit: 120 requests/minute/IP (health + swagger excluded)

## License

MIT
