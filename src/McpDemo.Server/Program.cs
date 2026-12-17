using McpDemo.Server.Auth;
using McpDemo.Server.Data;
using McpDemo.Server.Tools;
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

// --- Authentication -------------------------------------------------------
// One bearer scheme accepts both credentials the demo supports: JWT access
// tokens from the built-in OAuth authorization server (the user path), and
// static configured API keys (the optional machine-to-machine path). The
// cookie scheme exists only for the demo login/consent pages.
builder.Services
    .AddAuthentication(DemoAuthOptions.SchemeName)
    .AddScheme<DemoAuthOptions, DemoBearerAuthenticationHandler>(
        DemoAuthOptions.SchemeName,
        options =>
        {
            builder.Configuration.GetSection("McpAuth").Bind(options);
            builder.Configuration.GetSection("OAuth").Bind(options);
        })
    .AddCookie(OAuthServerEndpoints.CookieScheme, options =>
    {
        options.Cookie.Name = "mcp-demo-login";
        options.SlidingExpiration = false;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    });
// The same bindings as the (named) scheme options above, registered for the
// default options instance that the OAuth endpoints and token service read.
builder.Services.Configure<DemoAuthOptions>(options =>
{
    builder.Configuration.GetSection("McpAuth").Bind(options);
    builder.Configuration.GetSection("OAuth").Bind(options);
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("read", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(ctx => ScopeChecks.HasScope(ctx.User, DemoScopes.Read)));
    options.AddPolicy("artifacts", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(ctx => ScopeChecks.HasScope(ctx.User, DemoScopes.Artifacts)));
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<AuthorizationCodeStore>();
builder.Services.AddSingleton<DemoTokenService>();
builder.Services.AddSingleton<NotebookStore>();
builder.Services.AddSingleton<ArtifactStore>();
builder.Services.AddScoped<ToolContext>();

// --- MCP server ------------------------------------------------------------
// Streamable HTTP transport; tools are discovered from this assembly.
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

// --- OAuth authorization server (discovery, login, consent, token) ---------
app.MapDemoOAuth();

// --- Plain HTTP surface ----------------------------------------------------
// Health is anonymous so load balancers and the verify script can poll it.
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/", () => Results.Ok(new
{
    name = "aspnet-mcp-demo",
    description = "A small Model Context Protocol server built with ASP.NET Core on .NET 10.",
    mcpEndpoint = "/mcp (Streamable HTTP, OAuth 2.1 access token or static bearer key required)",
    protectedResourceMetadata = "/.well-known/oauth-protected-resource",
    authorizationServerMetadata = "/.well-known/oauth-authorization-server",
    httpApi = "/api/catalog and /api/artifact (same data as the MCP tools, same auth)",
}));

// The same catalog the MCP tools serve, exposed as a plain HTTP API so the
// two surfaces can be compared side by side.
app.MapGet("/api/catalog", (string? q) =>
        Results.Ok(q is null ? Catalog.Items : Catalog.Search(q)))
    .RequireAuthorization("read");

app.MapGet("/api/catalog/{id:int}", (int id) =>
        Catalog.Find(id) is { } item ? Results.Ok(item) : Results.NotFound())
    .RequireAuthorization("read");

// The same living artifact the MCP artifact tools operate on, over plain
// HTTP: query it with a read-scope token, update it with an artifacts-scope
// token, and either surface sees the other's changes immediately.
app.MapGet("/api/artifact", (HttpContext ctx, ArtifactStore artifacts) =>
        Results.Ok(artifacts.Get(ScopeChecks.UserName(ctx.User))))
    .RequireAuthorization("read");

app.MapPut("/api/artifact", (HttpContext ctx, ArtifactStore artifacts, ArtifactUpdate update) =>
    {
        ArtifactView view = artifacts.Get(ScopeChecks.UserName(ctx.User));
        if (update.Summary is not null)
        {
            view = artifacts.SetSummary(ScopeChecks.UserName(ctx.User), update.Summary);
        }
        if (update.Status is not null)
        {
            view = artifacts.SetStatus(ScopeChecks.UserName(ctx.User), update.Status);
        }
        return Results.Ok(view);
    })
    .RequireAuthorization("artifacts");

app.MapPost("/api/artifact/entries", (HttpContext ctx, ArtifactStore artifacts, ArtifactEntryInput input) =>
        Results.Ok(artifacts.Append(ScopeChecks.UserName(ctx.User), input.Text)))
    .RequireAuthorization("artifacts");

// --- MCP endpoint -----------------------------------------------------------
app.MapMcp("/mcp").RequireAuthorization();

app.Run();

/// <summary>Body for PUT /api/artifact; either field may be omitted.</summary>
public sealed record ArtifactUpdate(string? Summary, string? Status);

/// <summary>Body for POST /api/artifact/entries.</summary>
public sealed record ArtifactEntryInput(string Text);
