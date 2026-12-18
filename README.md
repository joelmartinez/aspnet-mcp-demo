# Support Case Investigation Demo

This ASP.NET Core/.NET 10 demo serves a fictional support case over [Model Context Protocol](https://modelcontextprotocol.io) (MCP) and exposes the same investigation file over HTTP. Each authenticated identity is seeded with one case, a timeline, and relevant knowledge articles. The file starts `open` and empty. The first finding or assessment moves it to `investigating`; completing it requires both and makes the file read-only. Data lives in memory and resets on restart.

## Run locally

```shell
dotnet run --project src/McpDemo.Server
```

On the machine running the server, open [the local landing page](http://localhost:5000/) and paste its **Copy this to your agent** block into your MCP-capable client. The block tells the agent to add the server to its own harness configuration, preserving unrelated settings, then list the seven MCP tools and work the assigned case. No manual client setup is required before pasting it.

## Connect your client

The local Streamable HTTP endpoint is `http://localhost:5000/mcp`. OAuth discovery is at `http://localhost:5000/.well-known/oauth-protected-resource` and `http://localhost:5000/.well-known/oauth-authorization-server`. For a deployed server, set `OAuth__Issuer` to its public base URL (without a trailing slash), then paste the block from that server's landing page so the URLs match discovery.

For OAuth, connect without a bearer header to discover the server. Use a preconfigured public client ID if needed; the demo does not implement client registration or refresh tokens. Sign in as `alice` or `bob` with password `demo` and approve both `read` and `artifacts`.

For a headless client or one that requires registration, set `ASPNET_MCP_DEMO_KEY=demo-key-change-me` in the connecting process's environment for the local demo and have the harness send its value as an `Authorization: Bearer` credential. This grants both scopes as the separate `local-demo` identity. For a deployed server, use its key from `McpAuth:ApiKeys`, not the local demo credentials.

In OpenCode v2 the agent creates a project-local remote server entry, disables OAuth for the static-key route, and disables code mode to expose the individual tools. It exports the demo key and a random `OPENCODE_PASSWORD`, then starts a private loopback service with `opencode serve --hostname 127.0.0.1 --port 0` from the project. Its first `opencode mcp list --server` check may show no servers while the service loads the entry; it retries on the same loopback URL, then uses `opencode run --server` there to list the tools and work the case in a fresh session.

For manual debugging, launch [MCP Inspector](https://github.com/modelcontextprotocol/inspector) with `npx @modelcontextprotocol/inspector`, choose Streamable HTTP, enter the endpoint and static bearer key, connect, then select **Tools → List Tools**. Reconnect without the key to inspect the OAuth challenge.

## Run the investigation

Verify the connection by listing the tools and expecting exactly the seven below. Call `get_case` without arguments, and use the returned `case.id` in subsequent calls. Search the timeline and knowledge base, fetch a relevant article, and record a finding with its supporting evidence. Set the current assessment, complete the investigation, then call `get_case` again to see the finished file.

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
