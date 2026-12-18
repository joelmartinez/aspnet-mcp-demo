# MCP Inspector

The [MCP Inspector](https://github.com/modelcontextprotocol/inspector) is a browser UI for poking at an MCP server: initialize a session, list tools, call them with a form, and read the raw JSON-RPC.

With your server running (see [Run locally](../README.md#run-locally) for a local instance), start Inspector:

```bash
npx @modelcontextprotocol/inspector
```

In the Inspector UI:

1. **Transport type:** Streamable HTTP
2. **URL:** Your server's MCP endpoint (replace `https://your-server.example/mcp` with your own endpoint, or use the endpoint in [Run locally](../README.md#run-locally) for a same-machine server).
3. **Authentication → Bearer Token:** The static key configured on your server (`demo-key-change-me` for the local demo only).
4. Click **Connect**, then **Tools → List Tools**.

Call `get_case` without arguments to discover the assigned case ID. Use it to search the timeline and knowledge base and read a relevant article. Record evidence with `append_finding`, set the assessment with `set_investigation_summary`, and call `complete_investigation`. Call `get_case` again to see the completed file. Compare it to `GET /api/cases/{caseId}/investigation` with the same bearer key.

Leave the bearer token out and reconnect to see how OAuth discovery starts with a `401` and the `WWW-Authenticate: Bearer resource_metadata="..."` challenge. See [the README](../README.md#authentication-and-verification) for the OAuth flow and the automated verifier.
