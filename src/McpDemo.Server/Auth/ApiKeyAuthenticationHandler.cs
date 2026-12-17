using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace McpDemo.Server.Auth;

/// <summary>
/// Options for the demo's bearer API-key authentication scheme.
/// Keys are configured under the "McpAuth:ApiKeys" section, e.g.
///   "McpAuth": { "ApiKeys": [ { "Name": "local-demo", "Key": "demo-key-change-me" } ] }
/// In a real deployment you would replace this handler with OAuth 2.1 / OIDC
/// bearer validation against your identity provider; the MCP endpoint does
/// not change. See the README's "Authentication" section.
/// </summary>
public sealed class ApiKeyAuthOptions : AuthenticationSchemeOptions
{
    public const string SchemeName = "ApiKeyBearer";

    public List<ApiKeyEntry> ApiKeys { get; set; } = [];
}

public sealed class ApiKeyEntry
{
    public required string Name { get; set; }
    public required string Key { get; set; }
}

/// <summary>
/// Validates an "Authorization: Bearer &lt;key&gt;" header against the configured
/// API keys and, on success, issues a principal whose name is the key's name,
/// so tool calls can be attributed to a caller in logs and audit trails.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<ApiKeyAuthOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<ApiKeyAuthOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization.FirstOrDefault();
        if (header is null || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        string presented = header["Bearer ".Length..].Trim();
        ApiKeyEntry? match = Options.ApiKeys.FirstOrDefault(
            k => !string.IsNullOrEmpty(k.Key) &&
                 string.Equals(k.Key, presented, StringComparison.Ordinal));

        if (match is null)
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid API key."));
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, match.Name)],
            Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
