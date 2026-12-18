using System.Net;

internal static class LandingPage
{
    public static string Render(string endpoint) => $$"""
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
            <dt>MCP endpoint (Streamable HTTP)</dt><dd><code>{{WebUtility.HtmlEncode(endpoint)}}</code></dd>
            <dt>Demo login</dt><dd><code>alice</code> or <code>bob</code>, password <code>demo</code></dd>
            <dt>Optional static bearer key</dt><dd><code>demo-key-change-me</code> (separate demo identity)</dd>
          </dl>
          <h2>Copy this to your agent</h2>
          <button type="button" id="copy">Copy prompt</button>
          <span id="feedback" role="status"></span>
          <pre id="prompt">Add a Streamable HTTP MCP server named support-case-demo at {{WebUtility.HtmlEncode(endpoint)}} to your own client configuration. If the client runs on a different machine, use the MCP endpoint on your own server's reachable host (for example, replace https://your-server.example/mcp with your deployed endpoint) in the commands below. Merge it with existing settings; do not overwrite unrelated servers.

        - Claude Code: claude mcp add --transport http support-case-demo {{WebUtility.HtmlEncode(endpoint)}}
          Then use /mcp in the session to authenticate.
        - Codex: codex mcp add support-case-demo --url {{WebUtility.HtmlEncode(endpoint)}}
          Then run codex mcp login support-case-demo.
        - Copilot CLI: copilot mcp add --transport http support-case-demo {{WebUtility.HtmlEncode(endpoint)}}
          Then use /mcp auth support-case-demo in the session if prompted.
        - OpenCode v2: copy clients/opencode.json from the demo repository into your
          project as opencode.json, or merge its "mcp.servers.support-case-demo" entry.
          Set its URL to {{WebUtility.HtmlEncode(endpoint)}}. Before starting OpenCode, run
          export ASPNET_MCP_DEMO_KEY=demo-key-change-me (local demo only; otherwise use
          your server's configured key). Run opencode mcp list to check that it is connected.
          This example uses a static bearer key (oauth: false), so skip browser sign-in.
        - VS Code: add an HTTP server under "servers" in .vscode/mcp.json.

        For the other clients, connect without a static header first. Follow OAuth discovery from the 401 challenge, then open the authorization URL your client generates. Ask me to sign in as alice or bob (password: demo) and approve read and artifacts. If this client requires OAuth registration that the demo does not advertise, report that and ask before using the optional demo bearer key instead.

        List the server's tools. Call get_case without arguments to discover the assigned caseId and see its investigation. Search the case timeline and knowledge base, then fetch a relevant article. Use append_finding to record evidence, set_investigation_summary to write the current assessment, and complete_investigation to finish. Reread with get_case and report the case ID, supporting evidence, and final status. If it is already complete, report the existing file instead of trying to edit it.</pre>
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
