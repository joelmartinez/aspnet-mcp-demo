using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace McpDemo.Server.Auth;

/// <summary>Scope names used by the demo's authorization policies and tools.</summary>
public static class DemoScopes
{
    public const string Read = "read";
    public const string Artifacts = "artifacts";
    public static readonly string[] All = [Read, Artifacts];
}

/// <summary>
/// Demo authentication options, bound from the "McpAuth" and "OAuth" config
/// sections. Static bearer keys are the optional machine-to-machine path;
/// OAuth-issued JWTs are the primary user path.
/// </summary>
public sealed class DemoAuthOptions : AuthenticationSchemeOptions
{
    public const string SchemeName = "DemoBearer";

    public List<ApiKeyEntry> ApiKeys { get; set; } = [];
    public string Issuer { get; set; } = "http://localhost:5000";
    public string Audience { get; set; } = "aspnet-mcp-demo";
    public string SigningKey { get; set; } = "demo-signing-key-change-me-0123456789abcdef";
    public int AccessTokenLifetimeMinutes { get; set; } = 10;

    public SymmetricSecurityKey SecurityKey => new(System.Text.Encoding.UTF8.GetBytes(SigningKey));

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidateIssuer = true,
        ValidIssuer = Issuer,
        ValidateAudience = true,
        ValidAudience = Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = SecurityKey,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
    };
}

public sealed class ApiKeyEntry
{
    public required string Name { get; set; }
    public required string Key { get; set; }
}

/// <summary>
/// One bearer scheme that accepts either credential the demo supports:
///   * a JWT access token issued by the built-in OAuth authorization server
///     (three dot-separated segments), validated against the demo signing key;
///   * a static configured API key (the optional machine-to-machine path).
/// On challenge it emits the RFC 9728 pointer
/// (WWW-Authenticate: Bearer resource_metadata="...") so MCP clients can
/// discover the authorization server and run the OAuth flow themselves.
/// </summary>
public sealed class DemoBearerAuthenticationHandler(
    IOptionsMonitor<DemoAuthOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<DemoAuthOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization.FirstOrDefault();
        if (header is null || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        string presented = header["Bearer ".Length..].Trim();

        // JWT access token issued by /token.
        if (presented.Count(c => c == '.') == 2)
        {
            try
            {
                var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
                ClaimsPrincipal principal = handler.ValidateToken(presented, Options.ValidationParameters, out _);
                return Task.FromResult(AuthenticateResult.Success(
                    new AuthenticationTicket(principal, Scheme.Name)));
            }
            catch (Exception ex)
            {
                return Task.FromResult(AuthenticateResult.Fail(ex.Message));
            }
        }

        // Static API key (optional path; gets the full demo scope set).
        ApiKeyEntry? match = Options.ApiKeys.FirstOrDefault(
            k => !string.IsNullOrEmpty(k.Key) &&
                 string.Equals(k.Key, presented, StringComparison.Ordinal));
        if (match is null)
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid bearer credential."));
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, match.Name),
            new(ClaimTypes.NameIdentifier, match.Name),
            new("auth_method", "static_key"),
        };
        claims.AddRange(DemoScopes.All.Select(s => new Claim("scope", s)));
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        string metadata = $"{Options.Issuer}/.well-known/oauth-protected-resource";
        Response.Headers.WWWAuthenticate =
            $"Bearer resource_metadata=\"{metadata}\", scope=\"{string.Join(' ', DemoScopes.All)}\"";
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }
}

/// <summary>Scope checks shared by authorization policies and MCP tools.</summary>
public static class ScopeChecks
{
    public static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.Claims
            .Where(c => c.Type == "scope")
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);

    public static string UserName(ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? user.FindFirstValue(ClaimTypes.Name)
        ?? "anonymous";
}
