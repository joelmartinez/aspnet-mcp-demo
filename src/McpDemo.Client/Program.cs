using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Protocol verification harness invoked by scripts/verify-mcp.ps1.
string mode = args[0];
string expectedId = args[1];
var endpoint = new Uri(Environment.GetEnvironmentVariable("MCP_ENDPOINT")
    ?? throw new InvalidOperationException("Set MCP_ENDPOINT."));
string token = Environment.GetEnvironmentVariable("MCP_API_KEY")
    ?? throw new InvalidOperationException("Set MCP_API_KEY.");
await using McpClient client = await McpClient.CreateAsync(new HttpClientTransport(new()
{
    Endpoint = endpoint,
    AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" },
}));
using var http = new HttpClient { BaseAddress = endpoint };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
string path = $"/api/cases/{expectedId}/investigation";
const string mcpFinding = "EVT-3: The export identity lost destination write permission after an access rotation.";
const string httpFinding = "EVT-4: After permission was restored, the manual export matched the source row count.";
const string assessment = "Destination permission loss caused the missing export. Recovery was verified manually; monitor the next scheduled run.";

var tools = (await client.ListToolsAsync()).Select(t => t.Name).Order(StringComparer.Ordinal).ToArray();
string[] expectedTools = ["append_finding", "complete_investigation", "get_case", "get_knowledge_article",
    "search_case_timeline", "search_knowledge_base", "set_investigation_summary"];
Check(tools.SequenceEqual(expectedTools), $"Unexpected tool list: {string.Join(", ", tools)}");

if (mode == "write-only")
{
    await Reject("get_case", "requires the 'read' scope");
    await HttpCheck(HttpStatusCode.Forbidden);
    Check((await Call("append_finding", ("caseId", expectedId), ("text", "EVT-1: destination rejected writes.")))
        .GetProperty("status").GetString() == "investigating", "An artifacts-only token should be able to append.");
    Console.WriteLine("OK: artifacts-only token can write but cannot read over MCP or HTTP.");
    return;
}

JsonElement discovered = await Call("get_case");
string? caseId = discovered.GetProperty("case").GetProperty("id").GetString();
Check(caseId == expectedId, $"Expected case {expectedId}, got {caseId}.");
JsonElement file = discovered.GetProperty("investigation");
await MatchHttp(file);

switch (mode)
{
    case "workflow":
        Check(file.GetProperty("status").GetString() == "open" && file.GetProperty("findings").GetArrayLength() == 0,
            "The seeded investigation should be open and empty.");
        JsonElement allEvents = await Call("search_case_timeline", ("caseId", expectedId));
        Check(allEvents.GetArrayLength() == 4 &&
            allEvents.EnumerateArray().Select(e => e.GetProperty("atUtc").GetDateTimeOffset()).SequenceEqual(
                allEvents.EnumerateArray().Select(e => e.GetProperty("atUtc").GetDateTimeOffset()).Order()),
            "The full timeline should have four chronological events.");
        JsonElement events = await Call("search_case_timeline", ("caseId", expectedId), ("query", "ROTATION"));
        Check(events.GetArrayLength() == 1 && events[0].GetProperty("id").GetString() == "EVT-3",
            "Timeline search did not return the permission change.");
        JsonElement articles = await Call("search_knowledge_base", ("caseId", expectedId), ("query", "row count"));
        Check(articles.GetArrayLength() == 1, "Knowledge search should return the matching article.");
        JsonElement article = await Call("get_knowledge_article", ("caseId", expectedId),
            ("articleId", articles[0].GetProperty("id").GetString()));
        Check(article.GetProperty("guidance").GetString()?.Contains("next scheduled run") == true,
            "The fetched article did not contain the recovery guidance.");
        await Reject("get_knowledge_article", "Article not found", ("caseId", expectedId), ("articleId", "missing"));
        await Reject("complete_investigation", "before completing", ("caseId", expectedId));
        await Reject("append_finding", "cannot be blank", ("caseId", expectedId), ("text", " "));
        await HttpCheck(HttpStatusCode.BadRequest, " ");
        await MatchHttp(file);
        file = await Call("append_finding", ("caseId", expectedId), ("text", mcpFinding));
        Check(file.GetProperty("status").GetString() == "investigating" &&
            file.GetProperty("findings")[0].GetProperty("text").GetString() == mcpFinding, "MCP finding did not persist.");
        await MatchHttp(file);
        using (HttpResponseMessage added = await http.PostAsJsonAsync($"{path}/findings", new { text = httpFinding }))
        {
            added.EnsureSuccessStatusCode();
            file = (await ReadCase()).GetProperty("investigation");
            Check(JsonElement.DeepEquals(file, await added.Content.ReadFromJsonAsync<JsonElement>()) &&
                file.GetProperty("findings")[1].GetProperty("text").GetString() == httpFinding, "HTTP finding was not visible over MCP.");
        }
        file = await Call("set_investigation_summary", ("caseId", expectedId), ("summary", assessment));
        Check(file.GetProperty("status").GetString() == "investigating" &&
            file.GetProperty("currentAssessment").GetString() == assessment, "Current assessment did not persist.");
        file = await Call("complete_investigation", ("caseId", expectedId));
        Check(file.GetProperty("status").GetString() == "complete", "Investigation did not complete.");
        await Reject("append_finding", "already complete", ("caseId", expectedId), ("text", "Must not stick."));
        await HttpCheck(HttpStatusCode.Conflict, "Must not stick.");
        Check(JsonElement.DeepEquals(file, (await ReadCase()).GetProperty("investigation")), "Completed file changed.");
        await MatchHttp(file);
        Console.WriteLine($"OK: {caseId} investigation completed; all seven tools and bidirectional HTTP visibility verified.");
        break;

    case "isolated":
        Check(file.GetProperty("status").GetString() == "open" && file.GetProperty("findings").GetArrayLength() == 0,
            "The other user's case was not isolated.");
        await Reject("get_case", "Case not found", ("caseId", args[2]));
        await Reject("append_finding", "Case not found", ("caseId", args[2]), ("text", "Not my case."));
        using (HttpResponseMessage other = await http.GetAsync($"/api/cases/{args[2]}/investigation"))
        {
            Check(other.StatusCode == HttpStatusCode.NotFound, "Another user's case was not hidden over HTTP.");
        }
        Console.WriteLine($"OK: {caseId} is isolated; another user's case is inaccessible over MCP and HTTP.");
        break;

    case "read-only":
        await Reject("append_finding", "requires the 'artifacts' scope", ("caseId", expectedId), ("text", "Must not stick."));
        await Reject("set_investigation_summary", "requires the 'artifacts' scope", ("caseId", expectedId), ("summary", "Must not stick."));
        await Reject("complete_investigation", "requires the 'artifacts' scope", ("caseId", expectedId));
        await HttpCheck(HttpStatusCode.Forbidden, "Must not stick.");
        await MatchHttp(file);
        Console.WriteLine("OK: read-only token can read but cannot write over MCP or HTTP.");
        break;

    default:
        throw new ArgumentException($"Unknown verification mode: {mode}");
}

Task<JsonElement> ReadCase() => Call("get_case", ("caseId", expectedId));

async Task MatchHttp(JsonElement expected) => Check(
    JsonElement.DeepEquals(expected, await http.GetFromJsonAsync<JsonElement>(path)),
    "MCP and HTTP investigation files differ.");

async Task HttpCheck(HttpStatusCode expected, string? text = null)
{
    using HttpResponseMessage response = text is null
        ? await http.GetAsync(path)
        : await http.PostAsJsonAsync($"{path}/findings", new { text });
    Check(response.StatusCode == expected, $"Expected HTTP {(int)expected}, got {(int)response.StatusCode}.");
}

async Task<JsonElement> Call(string tool, params (string Key, object? Value)[] arguments)
{
    CallToolResult result = await client.CallToolAsync(tool, arguments.ToDictionary(a => a.Key, a => a.Value));
    string text = ToolText(result);
    Check(result.IsError != true, $"{tool} failed: {text}");
    using JsonDocument document = JsonDocument.Parse(text);
    return document.RootElement.Clone();
}

async Task Reject(string tool, string reason, params (string Key, object? Value)[] arguments)
{
    CallToolResult result = await client.CallToolAsync(tool, arguments.ToDictionary(a => a.Key, a => a.Value));
    string text = ToolText(result);
    Check(result.IsError == true && text.Contains(reason, StringComparison.OrdinalIgnoreCase),
        $"{tool} did not reject the call with '{reason}': {text}");
}

static string ToolText(CallToolResult result) =>
    string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));

static void Check(bool success, string message)
{
    if (!success)
    {
        throw new InvalidOperationException(message);
    }
}
