# aspnet-mcp-demo

A small, complete [Model Context Protocol](https://modelcontextprotocol.io) (MCP) server built with **ASP.NET Core on .NET 10**, using the official [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk).

It is deliberately tiny but structurally honest: the same shape you would use for a real service — Streamable HTTP transport, **OAuth 2.1 authorization** (RFC 9728 discovery, authorization code + PKCE, short-lived JWT access tokens with scopes) with an optional static bearer key for machine-to-machine calls, per-user data scoped to the token's user, tools over shared application data, a plain HTTP API serving the same data for comparison, a real MCP client, client configuration examples for Claude Code, Codex, and Copilot, an end-to-end verification script, and CI.

## What's inside

| Piece | Where |
|---|---|
| MCP server (Streamable HTTP at `/mcp`) | `src/McpDemo.Server` |
| Tools (12) | `src/McpDemo.Server/Tools/DemoTools.cs` |
| OAuth authorization server (metadata, `/authorize`, `/login`, `/token`) | `src/McpDemo.Server/Auth/OAuthServer.cs` |
| Bearer auth (JWT or static key) + RFC 9728 challenge | `src/McpDemo.Server/Auth/DemoAuth.cs` |
| Per-user notebook + living artifact stores | `src/McpDemo.Server/Data/UserData.cs` |
| Plain HTTP API over the same data | `GET /api/catalog`, `GET/PUT /api/artifact`, … |
| Sample MCP client (console) | `src/McpDemo.Client` |
| Client configs (Claude Code, Codex, Copilot, VS Code, Inspector) | `clients/` |
| End-to-end verification | `scripts/verify-mcp.sh` |
| CI (build + verify) | `.github/workflows/ci.yml` |

### Tools

| Tool | Scope | What it does |
|---|---|---|
| `echo` | any token | Echoes a message back — the connectivity/auth smoke test |
| `add`, `multiply` | any token | Stateless arithmetic |
| `get_current_utc_time` | any token | Server's current UTC time (ISO 8601) |
| `search_catalog` | `read` | Free-text search over a sample product catalog |
| `get_catalog_item` | `read` | One catalog item by id |
| `add_note` | `artifacts` | Adds a note to **your own** notebook |
| `list_notes` | `read` | Lists **your own** notebook, oldest first |
| `get_artifact` | `read` | Your living artifact: title, summary, status, entries |
| `append_artifact_entry` | `artifacts` | Appends an entry to your living artifact |
| `set_artifact_summary` | `artifacts` | Replaces your artifact's summary |
| `set_artifact_status` | `artifacts` | Sets your artifact's status |

The catalog tools and the `/api/catalog` HTTP endpoints read from the **same** in-memory data source (`src/McpDemo.Server/Data/Catalog.cs`), and the artifact tools and `/api/artifact` read and write the **same** per-user artifact store — so you can compare exactly what an agent sees through MCP with what a browser or `curl` sees through HTTP, and watch a change made on one surface appear on the other.

### Per-user data: the notebook and the living artifact

Everything user-shaped is keyed by the token's user (`sub` claim). The first time a user shows up, two things are seeded for them:

- **A notebook** with two welcome notes. `add_note` / `list_notes` only ever touch the caller's own notebook — alice cannot see bob's notes.
- **A living artifact**: one evolving document (title, summary, status, an append-only entry list, a version counter). The artifact tools grow and edit it over MCP; `GET /api/artifact`, `PUT /api/artifact`, and `POST /api/artifact/entries` query and update the *same* artifact over plain HTTP.

Tools and endpoints return **minimal projections** (`NoteView`, `ArtifactView`) — exactly the fields a caller needs, never the store's internals or the owner's identity beyond what the projection carries.

## Quick start

Prerequisite: the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
# Terminal 1 — run the server (listens on http://localhost:5000)
dotnet run --project src/McpDemo.Server

# Terminal 2 — run the sample client against it (static demo key)
dotnet run --project src/McpDemo.Client
```

The client connects, lists the tools, and calls several of them — including writing to the living artifact and reading it back:

```text
Connected to http://localhost:5000/mcp
Server: McpDemo.Server 1.0.0.0

Tools (12):
  - echo: Echoes a message back to the caller. ...
  - add: Adds two numbers and returns the sum.
  ...

echo -> Echo: hello from the demo client
add -> 42
search_catalog -> [{"id":3,"name":"Cobalt Water Bottle", ...}]
add_note -> {"id":3,"text":"First note from the demo client", ...}
get_artifact -> {"title":"local-demo's living artifact", "status":"seed", ...}
append_artifact_entry -> {..., "version":2, ...}
set_artifact_status -> {..., "status":"verified", ...}
get_artifact -> {..., "status":"verified", ...}
```

Or verify everything at once — build, discovery metadata, 401 behavior, the static-key client, the full OAuth flow, per-user scoping, and scope enforcement:

```bash
scripts/verify-mcp.sh
```

## Authentication

The MCP endpoint and the HTTP API require a bearer credential. Two kinds are accepted:

### OAuth 2.1 (the user path)

The server is both resource server and — for demo purposes — its own authorization server:

1. An unauthenticated request to `/mcp` gets **401** with
   `WWW-Authenticate: Bearer resource_metadata="http://localhost:5000/.well-known/oauth-protected-resource", scope="read artifacts"`.
2. The client fetches that **RFC 9728 protected-resource metadata**, which names the authorization server, then the **RFC 8414 authorization-server metadata** at `/.well-known/oauth-authorization-server`.
3. The client runs **authorization code + PKCE (S256)**: it sends the user to `/authorize`, the built-in **demo login** page signs them in (demo users `alice` and `bob`, password `demo`), and a **consent** page shows the requested scopes before a single-use, five-minute code is issued.
4. The client exchanges the code and its PKCE verifier at `/token` for a **JWT access token that lives 10 minutes**, carrying the user's `sub` and the granted scopes.

Two scopes exist: **`read`** (read-only tools and GET endpoints) and **`artifacts`** (write tools — notes and the living artifact — and the HTTP update endpoints). A read-only token that tries to write gets a tool error over MCP and **403** over HTTP.

Walk it by hand with curl: `scripts/verify-mcp.sh` does exactly this flow end to end and prints each step's result.

### Static bearer key (optional, machine-to-machine)

```http
Authorization: Bearer demo-key-change-me
```

Static keys are configuration, not code (`McpAuth:ApiKeys` in `appsettings.json`, overridable by environment variables). A static key's configured name becomes its user — the committed demo key acts as user `local-demo`, with its own seeded notebook and artifact — and it carries both scopes. Requests with no valid credential get `401`. (`/health`, `/`, and the `/.well-known/*` metadata are anonymous so health checks and discovery work.)

## Connect a real client

Ready-made configs live in [`clients/`](clients/). With OAuth-capable clients, omit the static-key header: the 401 challenge points the client at the metadata, and it runs the flow above (demo login: alice / bob, password `demo`).

- **Claude Code** — `clients/claude-code.mcp.json`, or one command:
  ```bash
  claude mcp add --transport http aspnet-mcp-demo http://localhost:5000/mcp \
    --header "Authorization: Bearer demo-key-change-me"
  ```
- **Codex** — `clients/codex.config.toml` (merge into `~/.codex/config.toml`; the key comes from an environment variable).
- **Copilot** — VS Code: `clients/vscode.mcp.json` (copy into `.vscode/mcp.json`). Copilot CLI: `clients/copilot-cli.mcp-config.json` (copy into `~/.copilot/mcp-config.json`).
- **MCP Inspector** — `clients/inspector.md` (the browser-based debugging UI).

### Connect prompt

Paste this into any MCP-capable assistant to have it wire itself up and prove the connection:

```text
Connect to the MCP server "aspnet-mcp-demo" at http://localhost:5000/mcp
(Streamable HTTP). If you need a credential, use the static demo key
"demo-key-change-me" as a bearer token; if your client supports OAuth,
follow the server's 401 resource_metadata challenge instead and sign in
as alice (password: demo), approving the read and artifacts scopes.
Once connected, list the tools, call echo with "connected", then call
get_artifact, append_artifact_entry with one sentence about what you
just did, and get_artifact again to show the entry landed.
```

## The HTTP API, for comparison

```bash
# With a token (static key shown; an OAuth JWT works the same way)
curl http://localhost:5000/api/catalog?q=kitchen \
  -H "Authorization: Bearer demo-key-change-me"

# Your living artifact — the same one the MCP artifact tools write
curl http://localhost:5000/api/artifact \
  -H "Authorization: Bearer demo-key-change-me"
curl -X PUT http://localhost:5000/api/artifact \
  -H "Authorization: Bearer demo-key-change-me" \
  -H 'Content-Type: application/json' \
  -d '{"status":"in-progress"}'

# Without a credential — 401
curl http://localhost:5000/api/catalog
```

The interesting difference is not the data — it is identical — but the contract: the HTTP API is a fixed set of endpoints a developer codes against, while the MCP endpoint lets a client *discover* the tools, their descriptions, and their parameter schemas at runtime and hand them to a model.

## Simplifications, and what production changes

This demo cuts corners on purpose; each one is a known swap, not a hidden flaw:

| Simplification here | In production |
|---|---|
| The app is its own authorization server, with two hard-coded demo users and a shared password | A real identity provider (Microsoft Entra ID, Auth0, Keycloak, …) issues the tokens; the app only validates them |
| HS256 symmetric signing key in configuration | Asymmetric keys (RS256) published at a JWKS endpoint; the resource server validates against the IdP's keys |
| Any `client_id`, any http/https redirect URI, no client authentication (public client + PKCE only) | Registered clients with exact redirect-URI allowlists; confidential clients authenticate |
| Codes, notebooks, and artifacts live in server memory and vanish on restart | A database with per-user rows; codes in a short-TTL store |
| Consent is one page with Approve/Deny | Branded consent with per-scope toggles, and an audit trail |
| Access tokens live 10 minutes with no refresh token | Same short access tokens, plus refresh-token rotation and revocation at the IdP |
| Static API keys are a first-class path | Kept only for trusted machine-to-machine callers, stored hashed, rotated, and scoped per key |
| Plain HTTP on localhost | HTTPS everywhere; the metadata and challenge URLs are the public issuer URL |

What does **not** change in production: the MCP surface. Tools, scopes, per-user data keying, and the HTTP comparison API are untouched by swapping the demo authorization server for a real IdP — authentication sits *in front of* MCP, not inside it, and that separation is the point of the demo's structure.

## Project layout

```text
src/McpDemo.Server/   ASP.NET Core host: MCP endpoint, HTTP API, OAuth, auth
  Auth/               Bearer handler (JWT + static key), OAuth server, tokens
  Data/               Shared catalog; per-user notebook and artifact stores
  Tools/              The MCP tools
src/McpDemo.Client/   Console MCP client (lists and calls the tools)
clients/              Config snippets for Claude Code, Codex, Copilot, VS Code, Inspector
scripts/              verify-mcp.sh — full end-to-end check, OAuth flow included
blog/                 A draft article about building this (unpublished)
```

## License

MIT — see [LICENSE](LICENSE).
