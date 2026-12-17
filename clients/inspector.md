# MCP Inspector

The [MCP Inspector](https://github.com/modelcontextprotocol/inspector) is a browser UI for poking at an MCP server: initialize a session, list tools, call them with a form, and read the raw JSON-RPC.

With the server running (`dotnet run --project src/McpDemo.Server`):

```bash
npx @modelcontextprotocol/inspector
```

In the Inspector UI:

1. **Transport type:** Streamable HTTP
2. **URL:** `http://localhost:5000/mcp`
3. **Authentication → Bearer token:** `demo-key-change-me`
4. Click **Connect**, then **Tools → List Tools**.

Try `echo` first, then `search_catalog` with `kitchen`. Leave the bearer token out and reconnect to watch the server answer `401` — that is the auth handler doing its job.
