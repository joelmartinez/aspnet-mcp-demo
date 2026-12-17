using System.ComponentModel;
using System.Security.Claims;
using McpDemo.Server.Auth;
using McpDemo.Server.Data;
using ModelContextProtocol.Server;

namespace McpDemo.Server.Tools;

/// <summary>
/// Access to the calling user, resolved from the bearer credential (OAuth JWT
/// or static key) by the authentication handler. Tools that touch user data
/// key everything by this name and check scopes here, because the MCP
/// endpoint itself only requires an authenticated caller.
/// </summary>
public sealed class ToolContext(IHttpContextAccessor http)
{
    public string User => ScopeChecks.UserName(http.HttpContext?.User
        ?? throw new InvalidOperationException("No authenticated caller."));

    public void RequireScope(string scope)
    {
        ClaimsPrincipal user = http.HttpContext?.User
            ?? throw new InvalidOperationException("No authenticated caller.");
        if (!ScopeChecks.HasScope(user, scope))
        {
            throw new InvalidOperationException(
                $"This tool requires the '{scope}' scope; the caller's token does not carry it.");
        }
    }
}

/// <summary>The simplest possible tool: proves the round trip works.</summary>
[McpServerToolType]
public sealed class EchoTools
{
    [McpServerTool, Description("Echoes a message back to the caller. A good first call to verify connectivity and auth.")]
    public static string Echo([Description("The message to echo back.")] string message) => $"Echo: {message}";
}

/// <summary>Small stateless calculation tools.</summary>
[McpServerToolType]
public sealed class MathTools
{
    [McpServerTool, Description("Adds two numbers and returns the sum.")]
    public static double Add(double a, double b) => a + b;

    [McpServerTool, Description("Multiplies two numbers and returns the product.")]
    public static double Multiply(double a, double b) => a * b;
}

/// <summary>Time tools.</summary>
[McpServerToolType]
public sealed class TimeTools
{
    [McpServerTool, Description("Returns the server's current date and time in UTC (ISO 8601).")]
    public static string GetCurrentUtcTime() => DateTimeOffset.UtcNow.ToString("O");
}

/// <summary>Read-only tools over the shared sample catalog (requires the read scope).</summary>
[McpServerToolType]
public sealed class CatalogTools(ToolContext context)
{
    [McpServerTool, Description("Searches the sample product catalog by name, category, or description text.")]
    public IEnumerable<CatalogItem> SearchCatalog(
        [Description("Free-text query, e.g. 'kitchen' or 'lamp'.")] string query)
    {
        context.RequireScope(DemoScopes.Read);
        return Catalog.Search(query);
    }

    [McpServerTool, Description("Gets one catalog item by its numeric id.")]
    public CatalogItem? GetCatalogItem([Description("The catalog item id.")] int id)
    {
        context.RequireScope(DemoScopes.Read);
        return Catalog.Find(id);
    }
}

/// <summary>
/// The caller's own notebook, scoped to the token's user and seeded on first
/// use. list_notes needs the read scope; add_note needs the artifacts scope.
/// </summary>
[McpServerToolType]
public sealed class NotesTools(ToolContext context, NotebookStore notebooks)
{
    [McpServerTool, Description("Adds a note to the caller's own notebook and returns the stored note.")]
    public NoteView AddNote([Description("The note text to store.")] string text)
    {
        context.RequireScope(DemoScopes.Artifacts);
        return notebooks.Add(context.User, text);
    }

    [McpServerTool, Description("Lists the caller's own notebook notes, oldest first.")]
    public IReadOnlyList<NoteView> ListNotes()
    {
        context.RequireScope(DemoScopes.Read);
        return notebooks.List(context.User);
    }
}

/// <summary>
/// The caller's living artifact: one evolving document per user, seeded on
/// first access. The same artifact is reachable over plain HTTP at
/// /api/artifact, so an MCP append is visible to an HTTP read and vice versa.
/// Reads need the read scope; writes need the artifacts scope.
/// </summary>
[McpServerToolType]
public sealed class ArtifactTools(ToolContext context, ArtifactStore artifacts)
{
    [McpServerTool, Description("Gets the caller's living artifact: title, summary, status, and every appended entry.")]
    public ArtifactView GetArtifact()
    {
        context.RequireScope(DemoScopes.Read);
        return artifacts.Get(context.User);
    }

    [McpServerTool, Description("Appends an entry to the caller's living artifact and returns the updated artifact.")]
    public ArtifactView AppendArtifactEntry([Description("The entry text to append.")] string text)
    {
        context.RequireScope(DemoScopes.Artifacts);
        return artifacts.Append(context.User, text);
    }

    [McpServerTool, Description("Replaces the summary of the caller's living artifact and returns the updated artifact.")]
    public ArtifactView SetArtifactSummary([Description("The new summary text.")] string summary)
    {
        context.RequireScope(DemoScopes.Artifacts);
        return artifacts.SetSummary(context.User, summary);
    }

    [McpServerTool, Description("Sets the status of the caller's living artifact (e.g. draft, in-progress, done) and returns the updated artifact.")]
    public ArtifactView SetArtifactStatus([Description("The new status.")] string status)
    {
        context.RequireScope(DemoScopes.Artifacts);
        return artifacts.SetStatus(context.User, status);
    }
}
