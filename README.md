# Support Case Investigation Demo

This ASP.NET Core/.NET 10 demo serves a fictional support case over [Model Context Protocol](https://modelcontextprotocol.io) (MCP) and exposes the same investigation file over HTTP. Each authenticated identity is seeded with one case, a timeline, and relevant knowledge articles. The file starts `open` and empty. The first finding or assessment moves it to `investigating`; completing it requires both and makes the file read-only. Data lives in memory and resets on restart.

## Run locally

```shell
dotnet run --project src/McpDemo.Server
```

On the machine running the server, open [the local landing page](http://localhost:5000/) and paste its **Copy this to your agent** block into your MCP-capable client. The local endpoint is `http://localhost:5000/mcp` (Streamable HTTP). Sign in as `alice` or `bob` with password `demo`, then approve the `read` and `artifacts` scopes.

## Connect your client

For a deployed server, open the landing page on your own host. Set `OAuth__Issuer` to that server's base URL (without a trailing slash). Replace `https://your-server.example/mcp` in the commands and client configuration examples below with your server's actual MCP endpoint, or with the local endpoint above if your client runs on the same machine as the server. Merge the relevant example into your client's existing configuration:

| Client | Setup |
| --- | --- |
| Claude Code | [Project `.mcp.json`](clients/claude-code.mcp.json), or `claude mcp add --transport http support-case-demo https://your-server.example/mcp`; authenticate from `/mcp`. |
| Codex | [User `~/.codex/config.toml`](clients/codex.config.toml), or `codex mcp add support-case-demo --url https://your-server.example/mcp`; run `codex mcp login support-case-demo`. |
| Copilot CLI | [User `~/.copilot/mcp-config.json`](clients/copilot-cli.mcp-config.json), or `copilot mcp add --transport http support-case-demo https://your-server.example/mcp`; run `/mcp auth support-case-demo` if prompted. |
| OpenCode v2 | [Project `opencode.json`](clients/opencode.json); follow the static bearer setup below. |
| VS Code | [Workspace `.vscode/mcp.json`](clients/vscode.mcp.json); start and authenticate the server from the MCP server list. |
| MCP Inspector | [Connection and debugging instructions](clients/inspector.md). |

Except for OpenCode, these examples start without a bearer header so the client can discover OAuth. The demo accepts a public client ID but does not implement client registration or refresh tokens. If your client requires registration the demo does not advertise, use its preconfigured public-client option if available, or configure a static bearer key explicitly. For the other JSON examples add `"headers": {"Authorization": "Bearer demo-key-change-me"}` to the server entry; for Codex use the commented `bearer_token_env_var` setting. The default key gives both scopes as the separate `local-demo` identity, not as Alice or Bob. It is configured under `McpAuth:ApiKeys`; do not use the example credentials outside this local demo.

### OpenCode v2

Copy [`clients/opencode.json`](clients/opencode.json) to `opencode.json` in the directory where you will run OpenCode, or merge its `mcp.servers.support-case-demo` entry into your existing project config. The example uses `http://localhost:5000/mcp`; replace that URL if your server is elsewhere. In the shell that will launch OpenCode, set the bearer key and check the connection:

```shell
export ASPNET_MCP_DEMO_KEY=demo-key-change-me # local demo only
opencode mcp list
```

If a fresh OpenCode service initially lists no MCP servers, run `opencode mcp list` again after it has loaded the project. Once `support-case-demo` is connected, paste the landing page's **Copy this to your agent** block into OpenCode. No browser sign-in is needed: the entry sets `oauth: false` to use the `Authorization` header instead of OAuth registration, which this demo does not advertise. It sets `codemode: false` so the investigation tools are exposed individually.

## Run the investigation

List the tools, call `get_case` without arguments, and use the returned `case.id` in subsequent calls. Search the timeline and knowledge base, fetch a relevant article, and record a finding with its supporting evidence. Set the current assessment, complete the investigation, then call `get_case` again to see the finished file.

| Tool | Scope | Purpose |
| --- | --- | --- |
| `get_case` | `read` | Gets the assigned case record and investigation; `caseId` is optional. |
| `search_case_timeline` | `read` | Searches chronological case events by `query`; omit it to see every event. |
| `search_knowledge_base` | `read` | Searches relevant articles by `query`; omit it to see all articles. |
| `get_knowledge_article` | `read` | Gets an article by `caseId` and `articleId`. |
| `append_finding` | `artifacts` | Appends evidence to the investigation. |
| `set_investigation_summary` | `artifacts` | Replaces the current assessment. |
| `complete_investigation` | `artifacts` | Finalizes the file once it has a finding and an assessment. |

With the same bearer credential, `GET /api/cases/{caseId}/investigation` (`read`) returns the investigation object from `get_case`. To see changes in the other direction, `POST /api/cases/{caseId}/investigation/findings` (`artifacts`) accepts `{"text":"..."}` and returns the updated file, immediately visible in MCP. Try the POST before completing; completed files reject writes. A case ID the caller does not own returns `404` over HTTP. For example, using the separate static-key case, replace `https://your-server.example` with your own server's base URL and set `ASPNET_MCP_DEMO_KEY` to the static key configured for that server:

```shell
curl -H "Authorization: Bearer $ASPNET_MCP_DEMO_KEY" \
  https://your-server.example/api/cases/CASE-1003/investigation
```

## Authentication and verification

An unauthenticated `/mcp` request gets `401` with a `WWW-Authenticate` challenge pointing to RFC 9728 protected-resource metadata. That metadata points to RFC 8414 authorization-server discovery. The client starts authorization code + S256 PKCE; the user signs in and approves consent. The client exchanges a single-use code and the PKCE verifier for a ten-minute JWT. The MCP tools enforce their individual scopes, and HTTP enforces equivalent policies (`401` for no valid credential, `403` for missing scope).

Run the end-to-end verification with PowerShell 7 and the .NET 10 SDK:

```shell
pwsh -NoProfile -File scripts/verify-mcp.ps1
```

The script builds the solution, starts a local server (default port `5080`, overridable with `-Port`), walks OAuth, and runs the bundled `src/McpDemo.Client` console **verification harness**. It checks anonymous endpoints, discovery, bearer authentication, tool results, lifecycle, user isolation, scope enforcement, and shared HTTP/MCP state in both directions. GitHub Actions runs the same script. To interact with the demo, use the landing page and your own MCP client, not the harness.

This is a local demo, not an identity provider. Use HTTPS, a real authorization server with registered clients, protected secrets, and durable per-user storage in production.
