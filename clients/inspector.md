# MCP Inspector

The [MCP Inspector](https://github.com/modelcontextprotocol/inspector) is a browser UI for poking at an MCP server: initialize a session, list tools, call them with a form, and read the raw JSON-RPC.

With the server running (`dotnet run --project src/McpDemo.Server`):

```bash
npx @modelcontextprotocol/inspector
```

In the Inspector UI:

1. **Transport type:** Streamable HTTP
2. **URL:** `http://localhost:5000/mcp`
3. **Authentication → Bearer Token:** `demo-key-change-me` (the static demo key)
4. Click **Connect**, then **Tools → List Tools**.

Try `echo` first, then `search_catalog` with `kitchen`, then the artifact tools: `get_artifact`, `append_artifact_entry`, `get_artifact` again to see the entry land.

Leave the bearer token out and reconnect to watch the server answer `401` with a `WWW-Authenticate: Bearer resource_metadata="..."` challenge — that pointer is how OAuth-capable clients discover the authorization server. To walk the OAuth flow by hand, follow the steps in the README's Authentication section (demo login: alice / bob, password `demo`).
