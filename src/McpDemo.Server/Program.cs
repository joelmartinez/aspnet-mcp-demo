using McpDemo.Server.Auth;
using McpDemo.Server.Data;
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

// --- Authentication -------------------------------------------------------
// Bearer API keys, validated by ApiKeyAuthenticationHandler. Keys come from
// configuration ("McpAuth:ApiKeys"), so production keys are supplied through
// environment variables or a secret store, never committed. Swap this scheme
// for JWT bearer / OAuth 2.1 in a real deployment; nothing else changes.
builder.Services
    .AddAuthentication(ApiKeyAuthOptions.SchemeName)
    .AddScheme<ApiKeyAuthOptions, ApiKeyAuthenticationHandler>(
        ApiKeyAuthOptions.SchemeName,
        options => builder.Configuration.GetSection("McpAuth").Bind(options));
builder.Services.AddAuthorization();

// --- MCP server ------------------------------------------------------------
// Streamable HTTP transport; tools are discovered from this assembly.
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

// --- Plain HTTP surface ----------------------------------------------------
// Health is anonymous so load balancers and the verify script can poll it.
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/", () => Results.Ok(new
{
    name = "aspnet-mcp-demo",
    description = "A small Model Context Protocol server built with ASP.NET Core on .NET 10.",
    mcpEndpoint = "/mcp (Streamable HTTP, bearer API key required)",
    httpApi = "/api/catalog (same data as the MCP catalog tools, bearer API key required)",
}));

// The same catalog the MCP tools serve, exposed as a plain HTTP API so the
// two surfaces can be compared side by side.
app.MapGet("/api/catalog", (string? q) =>
        Results.Ok(q is null ? Catalog.Items : Catalog.Search(q)))
    .RequireAuthorization();

app.MapGet("/api/catalog/{id:int}", (int id) =>
        Catalog.Find(id) is { } item ? Results.Ok(item) : Results.NotFound())
    .RequireAuthorization();

// --- MCP endpoint -----------------------------------------------------------
app.MapMcp("/mcp").RequireAuthorization();

app.Run();
