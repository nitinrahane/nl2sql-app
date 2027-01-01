# DataLens AI

Case study: https://nitinrahane.com/projects/nl2sql-app


Natural-language database explorer. Claude discovers schema, generates read-only SQL, executes it with retries, and returns insights plus charts. Clerk authenticates every user.

## Features

- **Clerk authentication**: the React app uses `@clerk/react`; the API validates Clerk JWTs and the `azp` claim
- **Agentic NL→SQL**: `POST /api/Agent/ask` runs a Claude tool-use loop
- **Per-user data**: connections and schema snapshots are scoped to the signed-in Clerk user
- **Session context**: each database keeps its discovered schema until that connection is deleted
- **Daily token budget**, audit events without questions, SQL text, or result rows
- **Visualization switcher**: table, KPI, bar, line, area, pie, scatter, heatmap, and 3D
- **Learning**: chart choices are remembered per user and database
- **SQL validation**: blocks writes, comments, stacked statements, and file-access functions

## Data retention

The app stores encrypted connection strings, schema snapshots, audit metadata, budget counters, and chart preferences. Query result rows, cell values, and exports are not persisted. Each connection keeps its schema until that connection is deleted, or until its connection string or database type changes.

## Tech stack

| Layer | Stack |
|-------|--------|
| API | .NET 10, Clerk JWT bearer, SQLite, Serilog |
| Domain | Core interfaces + Infrastructure (Dapper, Claude HTTP) |
| UI | React 19, Vite, Tailwind, Recharts, Clerk |

## Prerequisites

- .NET 10 SDK
- Node.js 20+
- Anthropic API key
- Clerk application keys for production, and for local runs that should require sign-in
- A target database (PostgreSQL recommended for local demos)

## Clerk setup

1. Create a Clerk application.
2. Copy the **Frontend API URL** into `Clerk__Authority` (example: `https://your-app.clerk.accounts.dev`).
3. Set `Clerk__AuthorizedParties__0` to the UI origin, for example `http://localhost:5173`.
4. Copy the publishable key into `client/.env` as `VITE_CLERK_PUBLISHABLE_KEY`.

Outside Development, the API refuses to start without Clerk authority and at least one authorized party. In local Development, if Clerk is not configured, authentication is temporarily bypassed so the rest of the product can be used. Setting Clerk configuration turns sign-in back on.

## Quick local demo

Rerunning the demo resets the `datalens_demo` database. The seed drops and recreates `customers`, `products`, `orders`, and `order_items`, so save any rows you added manually before running it again.

```bash
export ANTHROPIC_API_KEY='sk-ant-...'
./scripts/run-local-demo.sh
```

Until Clerk keys are available, the Development API and Vite UI skip sign-in and use a local development user. When you have Clerk keys, export `CLERK_AUTHORITY`, `CLERK_AUTHORIZED_PARTY`, and `VITE_CLERK_PUBLISHABLE_KEY` before running the script. The script then requires sign-in.

If port 5173 is taken:

```bash
UI_PORT=5174 CLERK_AUTHORIZED_PARTY=http://localhost:5174 ./scripts/run-local-demo.sh
```

## Setup

### Backend

```bash
cd Api
Anthropic__ApiKey="$ANTHROPIC_API_KEY" \
ASPNETCORE_ENVIRONMENT=Development \
dotnet run --launch-profile http
```

Add the Clerk variables when you want authentication enabled.

API: `http://localhost:5001`. App metadata is stored in `Api/datalens.db`.

Outside Development, set `Encryption__Key` (32+ characters) and `Encryption__IV` (16+ characters).

### Frontend

```bash
cd client
cp .env.example .env
# put your Clerk publishable key in .env
npm install
npm run dev
```

UI: `http://localhost:5173`.

## Security notes

- Every API route except `/api/Health` requires a Clerk bearer token when Clerk is configured
- Local Development temporarily bypasses authentication only while Clerk is unset
- Connection strings are encrypted at rest and never returned to the browser
- Generated SQL is validated as a single read-only SELECT before execution
- Audit records store fingerprints, row counts, and token usage, not questions or result data
- Rate limit: 120 requests/minute/IP (health excluded)
- Daily token budget defaults to 200,000 tokens per user

## License

MIT
