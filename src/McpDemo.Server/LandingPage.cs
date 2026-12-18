using System.Net;

internal static class LandingPage
{
    public static string Render(string issuer)
    {
        var baseUrl = WebUtility.HtmlEncode(issuer);
        return $$"""
        <!doctype html>
        <html lang="en">
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Support Case Investigation Demo</title>
        <style>
          body { font: 1.05rem/1.6 system-ui, sans-serif; max-width: 52rem; margin: 3rem auto; padding: 0 1rem; }
          pre { white-space: pre-wrap; overflow-wrap: anywhere; padding: 1rem; border: 1px solid; border-radius: .5rem; }
        </style>
        <main>
          <h1>Support Case Investigation Demo</h1>
          <p>Investigate a fictional support case with MCP. Review the event timeline, consult
          the knowledge base, and assemble an investigation file with findings and a current
          assessment. Each sign-in gets its own case.</p>
          <dl>
            <dt>MCP endpoint (Streamable HTTP)</dt><dd><code>{{baseUrl}}/mcp</code></dd>
            <dt>Demo login</dt><dd><code>alice</code> or <code>bob</code>, password <code>demo</code></dd>
            <dt>Optional static bearer key</dt><dd><code>demo-key-change-me</code> (separate demo identity)</dd>
          </dl>
          <h2>Copy this to your agent</h2>
          <button type="button" id="copy">Copy prompt</button>
          <span id="feedback" role="status"></span>
          <pre id="prompt">Add this server to your own harness configuration in whatever format your harness uses. Run the setup yourself rather than giving me instructions. Create or update only the support-case-demo entry; preserve unrelated settings.

        Server name: support-case-demo
        MCP endpoint (Streamable HTTP): {{baseUrl}}/mcp
        OAuth protected-resource discovery: {{baseUrl}}/.well-known/oauth-protected-resource
        OAuth authorization-server discovery: {{baseUrl}}/.well-known/oauth-authorization-server
        Required scopes: read and artifacts

        For OAuth, follow the 401 challenge and use authorization code with S256 PKCE. Use a preconfigured public client ID if needed; this demo does not offer client registration or refresh tokens. Open the client-generated authorization URL and ask me to sign in as alice or bob (password: demo) and approve both scopes.

        For a headless client or one that requires registration, use the optional static key instead. Set ASPNET_MCP_DEMO_KEY in the environment of the process that connects, and configure its Authorization header as Bearer followed by the value of that variable, using your harness's environment interpolation. For this local demo only, set ASPNET_MCP_DEMO_KEY=demo-key-change-me. For a deployed server, use its configured key. The key grants both scopes as local-demo, not as Alice or Bob.

        OpenCode v2: your first setup action should be to write or update the project-local opencode.json entry at mcp.servers.support-case-demo. The fields below are sufficient; do not download the full config schema or probe the server before writing the entry. Set type to remote, url to the MCP endpoint, oauth and codemode to false, and headers.Authorization to Bearer {env:ASPNET_MCP_DEMO_KEY}.

        To load that entry and key into a fresh OpenCode process, run opencode serve --hostname 127.0.0.1 --port 0 from the project with ASPNET_MCP_DEMO_KEY and a randomly generated OPENCODE_PASSWORD exported. Keep that private process running and read its loopback URL from the startup output. With the same password in the environment, run opencode mcp list --server against that URL. If the first response says no MCP servers are configured, wait briefly and retry against the SAME process until support-case-demo is connected; a new process would repeat the cold start. Do not use or stop a shared service.

        For the OpenCode inventory, send an authenticated MCP tools/list request to the MCP endpoint and print just the names; opencode mcp list and the OpenCode API status response do not list individual tools. Then run opencode run --server against the private OpenCode URL with --format json and --model set to your current model. Pass it the investigation instructions below, not the setup steps. Run this child command in a blocking shell call with a generous timeout and save its JSONL output to a transcript. Do not start another model turn or poll with the model while the child is running. The child should use the configured MCP tools, not raw HTTP, for the case. Report the actual results and stop only the private process you started.

        Verify the connection by listing the server's tools (MCP tools/list or your harness's tool inventory). Read just the names rather than dumping full tool schemas. Expect exactly seven tools: get_case, search_case_timeline, search_knowledge_base, get_knowledge_article, append_finding, set_investigation_summary, and complete_investigation. A connected-server status alone does not verify its tools.

        Work the assigned support case using those MCP tools. Call get_case without arguments to discover the assigned caseId. Use that ID to search the case timeline and knowledge base (omit query if a search returns nothing), then fetch a relevant article. Use append_finding to record evidence, set_investigation_summary to write the current assessment, and complete_investigation to finish. Reread with get_case and report the case ID, supporting evidence, and final status. If it is already complete, report the existing file instead of trying to edit it.</pre>
        </main>
        <script>
          document.getElementById("copy").addEventListener("click", async () => {
            const feedback = document.getElementById("feedback");
            try {
              await navigator.clipboard.writeText(document.getElementById("prompt").textContent);
              feedback.textContent = "Copied.";
            } catch {
              feedback.textContent = "Select the prompt and copy it manually.";
            }
          });
        </script>
        </html>
        """;
    }
}
