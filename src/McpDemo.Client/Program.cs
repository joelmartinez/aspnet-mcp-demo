using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// A minimal but real MCP client: it connects to the demo server over
// Streamable HTTP with the same bearer key the other clients use, lists the
// tools, and calls a few of them. Run the server first, then:
//
//   dotnet run --project src/McpDemo.Client
//
// Endpoint and key can be overridden:
//   MCP_ENDPOINT=http://localhost:5000/mcp MCP_API_KEY=demo-key-change-me dotnet run --project src/McpDemo.Client

string endpoint = Environment.GetEnvironmentVariable("MCP_ENDPOINT") ?? "http://localhost:5000/mcp";
string apiKey = Environment.GetEnvironmentVariable("MCP_API_KEY") ?? "demo-key-change-me";

var transport = new HttpClientTransport(new HttpClientTransportOptions
{
    Endpoint = new Uri(endpoint),
    AdditionalHeaders = new Dictionary<string, string>
    {
        ["Authorization"] = $"Bearer {apiKey}",
    },
});

await using McpClient client = await McpClient.CreateAsync(transport);

Console.WriteLine($"Connected to {endpoint}");
Console.WriteLine($"Server: {client.ServerInfo?.Name} {client.ServerInfo?.Version}");
Console.WriteLine();

IList<McpClientTool> tools = await client.ListToolsAsync();
Console.WriteLine($"Tools ({tools.Count}):");
foreach (McpClientTool tool in tools)
{
    Console.WriteLine($"  - {tool.Name}: {tool.Description}");
}
Console.WriteLine();

await CallAndPrint("echo", new Dictionary<string, object?> { ["message"] = "hello from the demo client" });
await CallAndPrint("add", new Dictionary<string, object?> { ["a"] = 19, ["b"] = 23 });
await CallAndPrint("search_catalog", new Dictionary<string, object?> { ["query"] = "kitchen" });
await CallAndPrint("add_note", new Dictionary<string, object?> { ["text"] = "First note from the demo client" });
await CallAndPrint("list_notes", new Dictionary<string, object?>());
await CallAndPrint("get_artifact", new Dictionary<string, object?>());
await CallAndPrint("append_artifact_entry", new Dictionary<string, object?> { ["text"] = "Entry appended by the demo client" });
await CallAndPrint("set_artifact_summary", new Dictionary<string, object?> { ["summary"] = "Summary set by the demo client" });
await CallAndPrint("set_artifact_status", new Dictionary<string, object?> { ["status"] = "verified" });
await CallAndPrint("get_artifact", new Dictionary<string, object?>());

async Task CallAndPrint(string toolName, Dictionary<string, object?> arguments)
{
    CallToolResult result = await client.CallToolAsync(toolName, arguments);
    string text = string.Join("\n", result.Content
        .OfType<TextContentBlock>()
        .Select(b => b.Text));
    Console.WriteLine($"{toolName} -> {text}");
}
