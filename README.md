# aspnet-mcp-demo

A small, complete [Model Context Protocol](https://modelcontextprotocol.io) (MCP) server built with **ASP.NET Core on .NET 10**, using the official [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk).

It is deliberately tiny but structurally honest: the same shape you would use for a real service — Streamable HTTP transport, authentication in front of the MCP endpoint, tools over shared application data, a plain HTTP API serving the same data for comparison, a real MCP client, client configuration examples, an end-to-end verification script, and CI.

## What's inside

| Piece | Where |
|---|---|
| MCP server (Streamable HTTP at `/mcp`) | `src/McpDemo.Server` |
| Tools (8) | `src/McpDemo.Server/Tools/DemoTools.cs` |
| Bearer API-key authentication | `src/McpDemo.Server/Auth/ApiKeyAuthenticationHandler.cs` |
| Plain HTTP API over the same data | `GET /api/catalog`, `GET /api/catalog/{id}` |
| Sample MCP client (console) | `src/McpDemo.Client` |
| Client configs (Claude Code, VS Code, Inspector) | `clients/` |
| End-to-end verification | `scripts/verify-mcp.sh` |
| CI (build + verify) | `.github/workflows/ci.yml` |

### Tools

| Tool | What it does |
|---|---|
| `echo` | Echoes a message back — the connectivity/auth smoke test |
| `add`, `multiply` | Stateless arithmetic |
| `get_current_utc_time` | Server's current UTC time (ISO 8601) |
| `search_catalog` | Free-text search over a sample product catalog |
| `get_catalog_item` | One catalog item by id |
| `add_note`, `list_notes` | A stateful pair over a shared in-memory notebook |

The catalog tools and the `/api/catalog` HTTP endpoints read from the **same** in-memory data source (`src/McpDemo.Server/Data/Catalog.cs`), so you can compare exactly what an agent sees through MCP with what a browser or `curl` sees through HTTP.

## Quick start

Prerequisite: the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
# Terminal 1 — run the server (listens on http://localhost:5000)
dotnet run --project src/McpDemo.Server

# Terminal 2 — run the sample client against it
dotnet run --project src/McpDemo.Client
```

The client connects with the demo API key, lists the tools, and calls several of them:

```text
Connected to http://localhost:5000/mcp
Server: McpDemo.Server 1.0.0.0

Tools (8):
  - echo: Echoes a message back to the caller. ...
  - add: Adds two numbers and returns the sum.
  ...

echo -> Echo: hello from the demo client
add -> 42
search_catalog -> [{"id":3,"name":"Cobalt Water Bottle", ...}]
add_note -> Stored note #1: First note from the demo client
list_notes -> ["First note from the demo client"]
```

Or verify everything at once — build, auth behavior, and the full MCP round trip:

```bash
scripts/verify-mcp.sh
```

## Authentication

Every request to `/mcp` and `/api/catalog` must carry a bearer API key:

```http
Authorization: Bearer demo-key-change-me
```

Requests without a valid key get `401`. (`/health` and `/` are anonymous so health checks and discovery work.)

Keys are configuration, not code. The committed `appsettings.json` contains one clearly-labeled demo key so the sample runs out of the box — **change it anywhere real**. Override without editing files:

```bash
# Environment variables override appsettings.json
McpAuth__ApiKeys__0__Name=ci \
McpAuth__ApiKeys__0__Key=a-real-secret \
dotnet run --project src/McpDemo.Server
```

Each key has a name; the handler puts that name on the request principal (`ClaimTypes.Name`), so logs and audit trails can attribute tool calls to a caller.

### Going to production: OAuth 2.1

API keys are the right size for a demo and for trusted machine-to-machine calls. The MCP specification's authorization story for user-facing servers is **OAuth 2.1**: the server acts as a resource server, validates JWT access tokens issued by your identity provider (Microsoft Entra ID, Auth0, a self-hosted IdP, …), checks the token audience and scopes, and returns `401` with a `WWW-Authenticate` challenge pointing clients at the authorization-server metadata so they can run the flow themselves.

Nothing about the MCP surface changes when you make that swap: replace `ApiKeyAuthenticationHandler` with `AddJwtBearer(...)`, keep `.RequireAuthorization()` on `MapMcp`, and the tools, client protocol, and data layer are untouched. Authentication sits *in front of* MCP, not inside it — that separation is the point of the demo's structure.

## Connect a real client

Ready-made configs live in [`clients/`](clients/):

- **Claude Code** — `clients/claude-code.mcp.json`, or one command:
  ```bash
  claude mcp add --transport http aspnet-mcp-demo http://localhost:5000/mcp \
    --header "Authorization: Bearer demo-key-change-me"
  ```
- **VS Code** — `clients/vscode.mcp.json` (copy into `.vscode/mcp.json`).
- **MCP Inspector** — `clients/inspector.md` (the browser-based debugging UI).

Any client that speaks MCP over Streamable HTTP and can send a header will work the same way.

## The HTTP API, for comparison

```bash
# With the key
curl http://localhost:5000/api/catalog?q=kitchen \
  -H "Authorization: Bearer demo-key-change-me"

# Without it — 401
curl http://localhost:5000/api/catalog
```

The interesting difference is not the data — it is identical — but the contract: the HTTP API is a fixed set of endpoints a developer codes against, while the MCP endpoint lets a client *discover* the tools, their descriptions, and their parameter schemas at runtime and hand them to a model.

## Project layout

```text
src/McpDemo.Server/   ASP.NET Core host: MCP endpoint, HTTP API, auth
  Auth/               Bearer API-key authentication handler
  Data/               The shared sample catalog
  Tools/              The MCP tools
src/McpDemo.Client/   Console MCP client (lists and calls the tools)
clients/              Config snippets for Claude Code, VS Code, Inspector
scripts/              verify-mcp.sh — full end-to-end check
blog/                 A draft article about building this (unpublished)
```

## License

MIT — see [LICENSE](LICENSE).
