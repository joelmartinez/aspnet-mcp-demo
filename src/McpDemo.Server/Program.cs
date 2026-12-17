using McpDemo.Server.Auth;
using McpDemo.Server.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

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
builder.Services.AddSingleton<CaseStore>();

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

app.MapGet("/", (IOptions<DemoAuthOptions> auth) =>
    Results.Content(LandingPage.Render($"{auth.Value.Issuer}/mcp"), "text/html; charset=utf-8"));

app.MapGet("/api/cases/{caseId}/investigation", (HttpContext ctx, CaseStore cases, string caseId) =>
        cases.Find(ScopeChecks.UserName(ctx.User), caseId) is { } supportCase
            ? Results.Ok(supportCase.Investigation) : Results.NotFound())
    .RequireAuthorization("read");

app.MapPost("/api/cases/{caseId}/investigation/findings", (HttpContext ctx, CaseStore cases, string caseId, FindingInput input) =>
    {
        if (cases.Find(ScopeChecks.UserName(ctx.User), caseId) is not { } supportCase)
        {
            return Results.NotFound();
        }
        try
        {
            return Results.Ok(supportCase.AppendFinding(input.Text));
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(ex.Message, statusCode: 400);
        }
        catch (InvestigationConflict ex)
        {
            return Results.Problem(ex.Message, statusCode: 409);
        }
    })
    .RequireAuthorization("artifacts");

// --- MCP endpoint -----------------------------------------------------------
app.MapMcp("/mcp").RequireAuthorization();

app.Run();

public sealed record FindingInput(string? Text);
