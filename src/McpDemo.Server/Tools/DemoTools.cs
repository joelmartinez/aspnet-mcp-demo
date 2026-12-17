using System.Collections.Concurrent;
using System.ComponentModel;
using McpDemo.Server.Data;
using ModelContextProtocol.Server;

namespace McpDemo.Server.Tools;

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

/// <summary>Read-only tools over the shared sample catalog.</summary>
[McpServerToolType]
public sealed class CatalogTools
{
    [McpServerTool, Description("Searches the sample product catalog by name, category, or description text.")]
    public static IEnumerable<CatalogItem> SearchCatalog(
        [Description("Free-text query, e.g. 'kitchen' or 'lamp'.")] string query) =>
        Catalog.Search(query);

    [McpServerTool, Description("Gets one catalog item by its numeric id.")]
    public static CatalogItem? GetCatalogItem([Description("The catalog item id.")] int id) =>
        Catalog.Find(id);
}

/// <summary>
/// A tiny stateful write/read pair: notes live in server memory only and are
/// shared by every connected caller. Shows how a tool can keep state, and why
/// a real service would put a database and per-user scoping behind it instead.
/// </summary>
[McpServerToolType]
public sealed class NotesTools
{
    private static readonly ConcurrentQueue<string> Notes = new();

    [McpServerTool, Description("Adds a short note to the shared in-memory notebook and returns the total note count.")]
    public static string AddNote([Description("The note text to store.")] string text)
    {
        Notes.Enqueue(text);
        return $"Stored note #{Notes.Count}: {text}";
    }

    [McpServerTool, Description("Lists every note currently in the shared in-memory notebook, oldest first.")]
    public static IEnumerable<string> ListNotes() => Notes.ToArray();
}
