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

The demo has twelve tools. Four echo text, do arithmetic, or report the time. Two read a sample catalog, two work with a notebook, and four read or update an artifact. An MCP client can list the tools at runtime and see their descriptions and parameter schemas. It does not need to know my HTTP routes.

## OAuth discovery and scopes

Without a credential, `/mcp` returns `401`. The `WWW-Authenticate` header points to the RFC 9728 protected resource metadata. That document tells the client which authorization server to use. The client can then fetch the RFC 8414 metadata to find the authorization and token endpoints.

The demo handles both sides of OAuth 2.1 so I can run it on localhost. The client sends an S256 PKCE challenge, and the user signs in and approves the requested scopes. The client sends its PKCE verifier when it trades the single-use authorization code for a JWT. The token lasts ten minutes and carries the user's identity and granted scopes.

`read` lets callers read the catalog, notebook, and artifact. `artifacts` lets them add notes and update the artifact. The HTTP routes use ASP.NET Core authorization policies. The MCP route requires a signed-in caller, and the tools check the scope for each operation. For machine calls, there's also an optional static bearer key. The local demo key has both scopes and its own user, `local-demo`.

## The notebook and the shared artifact

I give each user a notebook with two starter notes and one document that can change over time. I call that document a living artifact. It has a summary, a status, a list of entries, and a version number. The server takes the user identity from the credential, not from a tool argument.

Try calling `append_artifact_entry` over MCP and then reading `GET /api/artifact` with the same credential. The new entry is there because both use the same store. Change the status with `PUT /api/artifact` and call `get_artifact` to see the change in the other direction. Sign in as a different user and you get a different document.

## Running and checking the demo

From the repo root, with the .NET 10 SDK installed, start the server in one terminal and run the sample client in another:

```bash
# Terminal 1
dotnet run --project src/McpDemo.Server

# Terminal 2
dotnet run --project src/McpDemo.Client
```

The sample client uses the local demo key to connect to `http://localhost:5000/mcp`. I included [settings and instructions for Claude Code, Codex, Copilot CLI, VS Code, and the MCP Inspector](https://github.com/joelmartinez/aspnet-mcp-demo/tree/main/clients).

Run `scripts/verify-mcp.sh` for the end-to-end check. It walks through OAuth login, consent, and the PKCE exchange. It checks that Bob cannot see an entry Alice added and that a token with only `read` can fetch the artifact but gets `403` when it tries to update it over HTTP.

I would keep the tools and the data access in a real app, but not the demo login or the in-memory stores. I'd use a real identity provider, HTTPS, and a database. The useful bit to keep is that the MCP tools and HTTP routes work on the same data under the same permissions.
