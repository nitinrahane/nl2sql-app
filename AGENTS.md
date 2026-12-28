# AGENTS.md

## Cursor Cloud specific instructions

### Project overview

DataLens AI — a production-oriented agentic database explorer. Clerk authenticates users. Claude discovers schema, generates read-only SQL, executes queries with retry, and returns insights plus visualizations. .NET 10 API and React/TypeScript frontend.

### Architecture: Agentic Flow

`AgentOrchestrator` (`Infrastructure/Services/AgentOrchestrator.cs`) runs a Claude tool-use loop:

| Tool | Purpose |
|------|---------|
| `discover_schema` | Reuses the saved schema for that database until the connection is deleted |
| `execute_sql` | Validates a single SELECT and executes it (max 3 attempts, 500 rows) |
| `present_results` | Captures insights, visualization config, assumptions, limitations |

The loop stops at 10 iterations. `POST /api/Agent/ask` requires a Clerk bearer token and body `{ "question": "...", "databaseConfigId": N }`.

Each database keeps its discovered schema until that connection is deleted, or until its connection string or database type changes. Schema snapshots are persisted; query result rows are not.

### Services

| Service | Port | Start command |
|---------|------|---------------|
| Backend API | 5001 | see README Clerk + Anthropic env vars |
| Frontend (Vite) | 5173 | `cd client && npm run dev` |
| PostgreSQL | 5432 | `sudo service postgresql start` |

### Key commands

- **Restore backend:** `dotnet restore`
- **Build backend:** `dotnet build`
- **Run tests:** `dotnet test`
- **Frontend build:** `cd client && npm run build`

### Non-obvious caveats

- `Anthropic__ApiKey` is required before any agent call. Empty key fails when the agent service is constructed.
- Clerk is required outside Development. In Development, missing Clerk configuration temporarily bypasses authentication and uses user id `dev-local-user`.
- Frontend uses Clerk when `VITE_CLERK_PUBLISHABLE_KEY` is set. In Vite dev without that key, the UI runs with the temporary local bypass.
- This Cloud environment currently has Anthropic secrets only. Signed-in Clerk runs still need Clerk keys from the user.
- App metadata uses SQLite (`ConnectionStrings:AppDb`, default `datalens.db`).
- Frontend API base URL is `VITE_API_URL` or `http://localhost:5001/api`.
- Pomelo MySQL package emits NU1608 warnings (pre-existing).
- Agent calls take 15-30 seconds. Frontend timeout is 120s.
- Global rate limit is 120 req/min/IP. `/api/Health` is excluded and anonymous.
- Demo DB: `Host=127.0.0.1;Port=5432;Database=datalens_demo;Username=datalens;Password=datalens`.
- Large local fixture: `scripts/seed-large-postgres.sh` builds `datalens_large` (244 tables, millions of order rows). Agent prompts include full schema only when it is small; larger catalogs send question-relevant tables plus a table-name index. Queries are capped at 500 rows with LIMIT/TOP.
- `scripts/run-local-demo.sh` can run without Clerk in Development and then registers the demo Postgres connection.
