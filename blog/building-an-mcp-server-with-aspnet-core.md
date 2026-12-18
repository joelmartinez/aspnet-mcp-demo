---
title: "Building an MCP Server with ASP.NET Core and .NET 10"
description: "Build an MCP server with ASP.NET Core and .NET 10 using Streamable HTTP, OAuth 2.1 with PKCE, and tools that share data with an HTTP API."
published: true
---

# Building an MCP Server with ASP.NET Core and .NET 10

I wanted to see what it takes to let an AI client use the same data as a regular HTTP client. I built a [small MCP server](https://github.com/joelmartinez/aspnet-mcp-demo) with ASP.NET Core on .NET 10. The part I wanted to get right was not the `echo` tool. It was making sure a tool knew whose data it was allowed to read or change.

## The MCP endpoint

I used the official MCP C# SDK to discover tools from the server assembly and serve them over Streamable HTTP:

```csharp
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

// After setting up ASP.NET Core authentication and authorization:
app.MapMcp("/mcp").RequireAuthorization();
```

The demo has seven tools. Four read a support case, search its timeline and knowledge base, or fetch a specific knowledge article. Three build an investigation file by appending findings, setting the current assessment, and completing the investigation. An MCP client can list the tools at runtime and see their descriptions and parameter schemas. It does not need to know my HTTP routes.

## OAuth discovery and scopes

Without a credential, `/mcp` returns `401`. The `WWW-Authenticate` header points to the RFC 9728 protected resource metadata. That document tells the client which authorization server to use. The client can then fetch the RFC 8414 metadata to find the authorization and token endpoints.

The demo handles both sides of OAuth 2.1 so I can run it on localhost. The client sends an S256 PKCE challenge, and the user signs in and approves the requested scopes. The client sends its PKCE verifier when it trades the single-use authorization code for a JWT. The token lasts ten minutes and carries the user's identity and granted scopes.

`read` lets callers read the case, timeline, articles, and investigation file. `artifacts` lets them update the investigation. The HTTP routes use ASP.NET Core authorization policies. The MCP route requires a signed-in caller, and the tools check the scope for each operation. For machine calls, there's also an optional static bearer key. The local demo key has both scopes and its own user, `local-demo`.

## The shared investigation file

Each user starts with a fictional support case and evidence to review. The case has an open investigation file with room for findings and a current assessment. The server takes the user identity from the credential, not from a tool argument.

Try calling `append_finding` over MCP and then reading `GET /api/cases/{caseId}/investigation` with the same credential. Add another finding using `POST /api/cases/{caseId}/investigation/findings` and call `get_case` to see the change in the other direction. Sign in as a different user and you get a different case and investigation file.

## Running and checking the demo

From the repo root, with the .NET 10 SDK installed, start the server:

```bash
dotnet run --project src/McpDemo.Server
```

Open the landing page at `http://localhost:5000/` and paste the **Copy this to your agent** block into your own agent. That one block gives it the MCP endpoint, the OAuth discovery URLs, the `read` and `artifacts` scopes, the demo logins, and the optional static bearer key. Your agent writes the configuration in whatever format its harness uses, then verifies the connection by listing all seven tools. If it uses OAuth, you sign in and approve the scopes in your browser.

I tried this with OpenCode starting from an empty configuration. I gave it only the block from the landing page. It wrote its own configuration, connected on its own, and worked the support case through to completion.

Run `pwsh -NoProfile -File scripts/verify-mcp.ps1` for the end-to-end check. The PowerShell script walks through OAuth login, consent, and the PKCE exchange, then drives the console verification harness. It checks that Bob cannot access Alice's case and that a token with only `read` can fetch the investigation but gets `403` when it tries to update it over HTTP.

I would keep the tools and the data access in a real app, but not the demo login or the in-memory stores. I'd use a real identity provider, HTTPS, and a database. The useful bit to keep is that the MCP tools and HTTP routes work on the same data under the same permissions.
