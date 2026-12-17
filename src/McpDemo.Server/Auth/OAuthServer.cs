using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace McpDemo.Server.Auth;

/// <summary>
/// The demo's built-in users. Passwords are the same word for everyone on
/// purpose: this login exists so the OAuth flow can be exercised end to end
/// without standing up an identity provider. Production uses a real IdP.
/// </summary>
public static class DemoUsers
{
    public static readonly IReadOnlyDictionary<string, string> Passwords =
        new Dictionary<string, string> { ["alice"] = "demo", ["bob"] = "demo" };

    public static bool Validate(string user, string password) =>
        Passwords.TryGetValue(user, out string? expected) && expected == password;
}

public sealed record AuthorizationCode(
    string User,
    string ClientId,
    string RedirectUri,
    string CodeChallenge,
    string[] Scopes,
    DateTimeOffset ExpiresUtc);

/// <summary>Single-use, short-lived authorization codes, held in memory.</summary>
public sealed class AuthorizationCodeStore
{
    private readonly ConcurrentDictionary<string, AuthorizationCode> _codes = new();

    public string Issue(AuthorizationCode code)
    {
        string value = Base64Url(RandomNumberGenerator.GetBytes(32));
        _codes[value] = code;
        return value;
    }

    public bool TryRedeem(string value, out AuthorizationCode? code)
    {
        if (_codes.TryRemove(value, out AuthorizationCode? found) && found.ExpiresUtc > DateTimeOffset.UtcNow)
        {
            code = found;
            return true;
        }
        code = null;
        return false;
    }

    public static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Sha256Base64Url(string text) =>
        Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(text)));
}

/// <summary>Issues the demo's short-lived JWT access tokens.</summary>
public sealed class DemoTokenService(IOptions<DemoAuthOptions> options)
{
    private readonly DemoAuthOptions _options = options.Value;

    public (string Token, int ExpiresInSeconds) IssueAccessToken(string user, IEnumerable<string> scopes)
    {
        int lifetimeSeconds = _options.AccessTokenLifetimeMinutes * 60;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user),
            new(ClaimTypes.Name, user),
            new(ClaimTypes.NameIdentifier, user),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(JwtRegisteredClaimNames.Iat,
                EpochTime.GetIntDate(DateTime.UtcNow).ToString(), ClaimValueTypes.Integer64),
            new("auth_method", "oauth"),
        };
        claims.AddRange(scopes.Select(s => new Claim("scope", s)));

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddSeconds(lifetimeSeconds),
            signingCredentials: new SigningCredentials(_options.SecurityKey, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), lifetimeSeconds);
    }
}

/// <summary>
/// The built-in authorization server: RFC 9728 protected-resource metadata,
/// RFC 8414 authorization-server metadata, an authorization-code + PKCE flow
/// with a demo login and consent page, and the token endpoint. Deliberately
/// small; the README lists what a production deployment must replace.
/// </summary>
public static class OAuthServerEndpoints
{
    public const string CookieScheme = CookieAuthenticationDefaults.AuthenticationScheme;

    public static void MapDemoOAuth(this WebApplication app)
    {
        DemoAuthOptions auth = app.Services.GetRequiredService<IOptions<DemoAuthOptions>>().Value;

        // RFC 9728: how a client that got a 401 finds the authorization server.
        app.MapGet("/.well-known/oauth-protected-resource", () => Results.Json(new
        {
            resource = $"{auth.Issuer}/mcp",
            authorization_servers = new[] { auth.Issuer },
            scopes_supported = DemoScopes.All,
            bearer_methods_supported = new[] { "header" },
            resource_documentation = $"{auth.Issuer}/",
        }));

        // RFC 8414: the authorization server's own metadata.
        app.MapGet("/.well-known/oauth-authorization-server", () => Results.Json(new
        {
            issuer = auth.Issuer,
            authorization_endpoint = $"{auth.Issuer}/authorize",
            token_endpoint = $"{auth.Issuer}/token",
            response_types_supported = new[] { "code" },
            grant_types_supported = new[] { "authorization_code" },
            code_challenge_methods_supported = new[] { "S256" },
            scopes_supported = DemoScopes.All,
            token_endpoint_auth_methods_supported = new[] { "none" },
        }));

        app.MapGet("/authorize", async (HttpContext ctx) =>
        {
            AuthorizeRequest? req = AuthorizeRequest.FromQuery(ctx.Request.Query);
            if (req is null)
            {
                return Results.BadRequest(new { error = "invalid_request", error_description = "response_type=code, client_id, redirect_uri, and a S256 code_challenge are required." });
            }
            AuthenticateResult login = await ctx.AuthenticateAsync(CookieScheme);
            if (login.Succeeded is not true)
            {
                string returnUrl = ctx.Request.Path + ctx.Request.QueryString;
                return Results.Redirect($"/login?returnUrl={Uri.EscapeDataString(returnUrl)}");
            }
            string user = login.Principal!.FindFirstValue(ClaimTypes.Name)!;
            return Results.Content(ConsentHtml(req, user), "text/html");
        });

        app.MapGet("/login", (string? returnUrl) => Results.Content(LoginHtml(returnUrl ?? "/"), "text/html"));

        app.MapPost("/login", async (HttpContext ctx) =>
        {
            IFormCollection form = await ctx.Request.ReadFormAsync();
            string user = form["username"].ToString();
            string password = form["password"].ToString();
            string returnUrl = form["returnUrl"].ToString();
            if (!DemoUsers.Validate(user, password))
            {
                return Results.Content(LoginHtml(returnUrl, "Unknown user or wrong password. Demo users: alice / bob, password: demo."), "text/html", statusCode: 401);
            }
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, user)], CookieScheme);
            await ctx.SignInAsync(CookieScheme, new ClaimsPrincipal(identity));
            if (!returnUrl.StartsWith('/') || returnUrl.StartsWith("//"))
            {
                returnUrl = "/";
            }
            return Results.Redirect(returnUrl);
        });

        app.MapPost("/authorize/decision", async (HttpContext ctx) =>
        {
            AuthenticateResult login = await ctx.AuthenticateAsync(CookieScheme);
            if (login.Succeeded is not true)
            {
                return Results.Unauthorized();
            }
            IFormCollection form = await ctx.Request.ReadFormAsync();
            var req = new AuthorizeRequest(
                form["client_id"].ToString(),
                form["redirect_uri"].ToString(),
                form["scope"].ToString(),
                form["state"].ToString(),
                form["code_challenge"].ToString());
            string separator = req.RedirectUri.Contains('?') ? "&" : "?";
            if (form["decision"].ToString() != "approve")
            {
                return Results.Redirect($"{req.RedirectUri}{separator}error=access_denied&state={Uri.EscapeDataString(req.State)}");
            }
            var store = ctx.RequestServices.GetRequiredService<AuthorizationCodeStore>();
            string[] scopes = req.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Intersect(DemoScopes.All).ToArray();
            if (scopes.Length == 0)
            {
                scopes = DemoScopes.All;
            }
            string code = store.Issue(new AuthorizationCode(
                login.Principal!.FindFirstValue(ClaimTypes.Name)!,
                req.ClientId, req.RedirectUri, req.CodeChallenge, scopes,
                DateTimeOffset.UtcNow.AddMinutes(5)));
            return Results.Redirect($"{req.RedirectUri}{separator}code={code}&state={Uri.EscapeDataString(req.State)}");
        });

        app.MapPost("/token", async (HttpContext ctx) =>
        {
            IFormCollection form = await ctx.Request.ReadFormAsync();
            if (form["grant_type"].ToString() != "authorization_code")
            {
                return Results.BadRequest(new { error = "unsupported_grant_type" });
            }
            var store = ctx.RequestServices.GetRequiredService<AuthorizationCodeStore>();
            if (!store.TryRedeem(form["code"].ToString(), out AuthorizationCode? code) || code is null)
            {
                return Results.BadRequest(new { error = "invalid_grant", error_description = "Code is unknown, expired, or already used." });
            }
            if (code.ClientId != form["client_id"].ToString() ||
                code.RedirectUri != form["redirect_uri"].ToString() ||
                code.CodeChallenge != AuthorizationCodeStore.Sha256Base64Url(form["code_verifier"].ToString()))
            {
                return Results.BadRequest(new { error = "invalid_grant", error_description = "Client, redirect URI, or PKCE verifier does not match the authorization request." });
            }
            var tokens = ctx.RequestServices.GetRequiredService<DemoTokenService>();
            (string token, int expiresIn) = tokens.IssueAccessToken(code.User, code.Scopes);
            return Results.Json(new
            {
                access_token = token,
                token_type = "Bearer",
                expires_in = expiresIn,
                scope = string.Join(' ', code.Scopes),
            });
        });
    }

    private sealed record AuthorizeRequest(string ClientId, string RedirectUri, string Scope, string State, string CodeChallenge)
    {
        public static AuthorizeRequest? FromQuery(IQueryCollection q)
        {
            if (q["response_type"].ToString() != "code" ||
                string.IsNullOrWhiteSpace(q["client_id"]) ||
                string.IsNullOrWhiteSpace(q["redirect_uri"]) ||
                string.IsNullOrWhiteSpace(q["code_challenge"]) ||
                q["code_challenge_method"].ToString() is not ("" or "S256") ||
                !Uri.TryCreate(q["redirect_uri"].ToString(), UriKind.Absolute, out Uri? uri) ||
                uri.Scheme is not ("http" or "https"))
            {
                return null;
            }
            return new AuthorizeRequest(q["client_id"].ToString(), q["redirect_uri"].ToString(),
                q["scope"].ToString(), q["state"].ToString(), q["code_challenge"].ToString());
        }
    }

    private static string LoginHtml(string returnUrl, string? error = null) => $"""
        <!doctype html><html><head><title>Demo login</title></head><body>
        <h1>aspnet-mcp-demo — demo login</h1>
        {(error is null ? "" : $"<p role=\"alert\">{error}</p>")}
        <p>Demo users: <code>alice</code> / <code>bob</code>, password <code>demo</code>.
        This login exists only to exercise the OAuth flow; production uses a real identity provider.</p>
        <form method="post" action="/login">
          <input type="hidden" name="returnUrl" value="{System.Net.WebUtility.HtmlEncode(returnUrl)}" />
          <label>Username <input name="username" required /></label><br />
          <label>Password <input name="password" type="password" required /></label><br />
          <button type="submit">Sign in</button>
        </form></body></html>
        """;

    private static string ConsentHtml(AuthorizeRequest req, string user) => $"""
        <!doctype html><html><head><title>Consent</title></head><body>
        <h1>Authorize {System.Net.WebUtility.HtmlEncode(req.ClientId)}?</h1>
        <p>Signed in as <strong>{System.Net.WebUtility.HtmlEncode(user)}</strong>.
        The client <code>{System.Net.WebUtility.HtmlEncode(req.ClientId)}</code> asks for scopes:
        <code>{System.Net.WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(req.Scope) ? string.Join(' ', DemoScopes.All) : req.Scope)}</code></p>
        <form method="post" action="/authorize/decision">
          <input type="hidden" name="client_id" value="{System.Net.WebUtility.HtmlEncode(req.ClientId)}" />
          <input type="hidden" name="redirect_uri" value="{System.Net.WebUtility.HtmlEncode(req.RedirectUri)}" />
          <input type="hidden" name="scope" value="{System.Net.WebUtility.HtmlEncode(req.Scope)}" />
          <input type="hidden" name="state" value="{System.Net.WebUtility.HtmlEncode(req.State)}" />
          <input type="hidden" name="code_challenge" value="{System.Net.WebUtility.HtmlEncode(req.CodeChallenge)}" />
          <button type="submit" name="decision" value="approve">Approve</button>
          <button type="submit" name="decision" value="deny">Deny</button>
        </form></body></html>
        """;
}
