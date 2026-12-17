---
title: "Building an MCP Server with ASP.NET Core"
description: "A small, complete Model Context Protocol server on .NET 10: Streamable HTTP, bearer auth in front of the endpoint, tools over real data, and a client to prove it works."
published: false
status: draft — do not publish without review
---

# Building an MCP Server with ASP.NET Core

> **Draft status:** unpublished. This article accompanies the sample repo
> [aspnet-mcp-demo](https://github.com/joelmartinez/aspnet-mcp-demo); it goes
> live only after a human review pass.

Every team with an API is about to be asked the same question: "can my agent use it?" The Model Context Protocol (MCP) is the emerging answer — a standard way for AI clients to discover and call tools that you host. The good news for .NET developers is that you do not need a new stack to offer it. An MCP server can be an ordinary ASP.NET Core application, with the protocol as one more endpoint on the app you already know how to build, secure, and deploy.

I put together a small sample that shows the whole shape: an ASP.NET Core app on .NET 10 that serves MCP over Streamable HTTP, puts authentication in front of it, exposes a handful of tools over some sample data, and — because a protocol you cannot test is just a rumor — ships a real MCP client and a verification script that prove the round trip works.

## The whole server is embarrassingly small

With the official MCP C# SDK, standing up the endpoint is a few lines:

```csharp
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

app.MapMcp("/mcp").RequireAuthorization();
```

A tool is just a method with attributes:

```csharp
[McpServerTool, Description("Searches the sample product catalog by name, category, or description text.")]
public static IEnumerable<CatalogItem> SearchCatalog(string query) =>
    Catalog.Search(query);
```

The SDK generates the tool schema from the method signature and the descriptions. A client connecting to `/mcp` can list the tools, read what each one does and what it takes, and call them — no codegen, no client library written against my API specifically.

## Authentication sits in front of MCP, not inside it

This is the design point I care most about, because it is the one people get tangled up in. The MCP endpoint does not need its own login system, its own users, or its own sessions. It is a route on your web app, and it should ride the same authentication as everything else on that app.

In the sample, that is a bearer API key validated by a small `AuthenticationHandler`, with `.RequireAuthorization()` on the MCP route doing the enforcement. Requests without a valid key get a `401` before the protocol ever sees them. Each key carries a name that lands on the request principal, so tool calls can be attributed in logs.

For a production, user-facing server, you would swap the key handler for JWT bearer validation against your identity provider — MCP's authorization story is OAuth 2.1, with the server acting as a resource server that checks token audience and scopes. The important part is what does *not* change in that swap: the tools, the transport, and the data layer are untouched. Auth is a door you put in front of the endpoint, and you already own a door.

## Same data, two doors

To make the contrast concrete, the sample serves its little product catalog twice: as MCP tools (`search_catalog`, `get_catalog_item`) and as a plain HTTP API (`GET /api/catalog`), both reading from the same in-memory source. The data is identical; the contract is not. The HTTP API is a fixed set of endpoints a developer codes against. The MCP endpoint lets a client discover the operations, their descriptions, and their parameter schemas at runtime and hand them to a model. That discovery step is the entire difference, and it is why "just add MCP" is a smaller project than most teams expect: the service underneath is the one you already have.

## Prove it like you mean it

Samples rot when nobody runs them, so the repo verifies itself. `scripts/verify-mcp.sh` builds the solution, starts the server, and checks five things: `/health` answers anonymously; `/mcp` rejects a keyless request with `401`; `/api/catalog` does the same; a real MCP client connects with the key, lists all eight tools, and calls several of them; and the HTTP API answers with the key. CI runs the build and that same script on every push, so the README's claims stay true or the build goes red.

## Try it

The repo is [github.com/joelmartinez/aspnet-mcp-demo](https://github.com/joelmartinez/aspnet-mcp-demo). Clone it, run the server, run the client, then point a real MCP client at it — configs for Claude Code, VS Code, and the MCP Inspector are in the `clients/` folder. Once the shape clicks, replacing the sample catalog with your own service's data is the whole job.
