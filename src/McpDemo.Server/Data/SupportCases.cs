using System.Collections.Concurrent;

namespace McpDemo.Server.Data;

public sealed record CaseRecord(string Id, string Title, string Description);
public sealed record CaseEvent(string Id, DateTimeOffset AtUtc, string Description);
public sealed record KnowledgeArticle(string Id, string Title, string Summary, string Guidance);
public sealed record Finding(DateTimeOffset AtUtc, string Text);
public sealed record InvestigationFile(
    string CaseId, string Status, string CurrentAssessment, IReadOnlyList<Finding> Findings);
public sealed record CaseView(CaseRecord Case, InvestigationFile Investigation);

public sealed class CaseStore
{
    private readonly ConcurrentDictionary<string, SupportCase> _cases = new();

    public SupportCase? Find(string user, string? caseId)
    {
        SupportCase own = _cases.GetOrAdd(user, static name => new SupportCase(name switch
        {
            "alice" => "CASE-1001",
            "bob" => "CASE-1002",
            "local-demo" => "CASE-1003",
            _ => $"CASE-{Guid.NewGuid():N}",
        }));
        return caseId is null || own.Record.Id.Equals(caseId, StringComparison.OrdinalIgnoreCase) ? own : null;
    }
}

public sealed class SupportCase(string id)
{
    private static readonly IReadOnlyList<CaseEvent> Timeline = Array.AsReadOnly<CaseEvent>(
    [
        new("EVT-1", new(2025, 1, 15, 8, 30, 0, TimeSpan.Zero),
            "The scheduled export exceeded its retry limit after the destination rejected writes."),
        new("EVT-2", new(2025, 1, 15, 8, 45, 0, TimeSpan.Zero),
            "A support request reported that the daily file was missing. The source records were still present."),
        new("EVT-3", new(2025, 1, 15, 9, 0, 0, TimeSpan.Zero),
            "The support team found that the export identity lost write permission after an access rotation."),
        new("EVT-4", new(2025, 1, 15, 9, 20, 0, TimeSpan.Zero),
            "Write permission was restored. A manual export completed and its row count matched the source."),
    ]);

    private static readonly IReadOnlyList<KnowledgeArticle> Articles = Array.AsReadOnly<KnowledgeArticle>(
    [
        new("KB-101", "Diagnose a missing scheduled export",
            "Correlate destination write errors with changes to the export identity.",
            "Confirm that source records remain intact. Check the destination write permission and compare the first rejected write with recent access changes."),
        new("KB-102", "Verify export recovery",
            "Check the output after restoring destination access.",
            "Run a manual export and compare its row count with the source. Monitor the next scheduled run before declaring the recurrence risk resolved."),
    ]);

    private readonly object _gate = new();
    private InvestigationFile _file = new(id, "open", "", Array.Empty<Finding>());

    public CaseRecord Record { get; } = new(id, "Scheduled export did not arrive",
        "A daily export was missing from its destination. Determine the cause and document the evidence and recovery.");

    public InvestigationFile Investigation
    {
        get { lock (_gate) { return _file; } }
    }

    public IEnumerable<CaseEvent> SearchTimeline(string? query) =>
        Timeline.Where(e => Matches(query, e.Id, e.Description));

    public IEnumerable<KnowledgeArticle> SearchKnowledgeBase(string? query) =>
        Articles.Where(a => Matches(query, a.Id, a.Title, a.Summary, a.Guidance));

    public KnowledgeArticle? GetKnowledgeArticle(string articleId) =>
        Articles.FirstOrDefault(a => a.Id.Equals(articleId, StringComparison.OrdinalIgnoreCase));

    public InvestigationFile AppendFinding(string? text) => Update(file =>
        file with
        {
            Status = "investigating",
            Findings = Array.AsReadOnly<Finding>([.. file.Findings, new(DateTimeOffset.UtcNow, Required(text, "Finding"))]),
        });

    public InvestigationFile SetSummary(string summary) => Update(file =>
        file with { Status = "investigating", CurrentAssessment = Required(summary, "Assessment") });

    public InvestigationFile Complete() => Update(file =>
        file.Findings.Count > 0 && file.CurrentAssessment.Length > 0
            ? file with { Status = "complete" }
            : throw new InvestigationConflict("Record at least one finding and a current assessment before completing the investigation."));

    private InvestigationFile Update(Func<InvestigationFile, InvestigationFile> change)
    {
        lock (_gate)
        {
            if (_file.Status == "complete")
            {
                throw new InvestigationConflict("The investigation is already complete.");
            }
            return _file = change(_file);
        }
    }

    private static string Required(string? value, string field) => !string.IsNullOrWhiteSpace(value)
        ? value.Trim()
        : throw new ArgumentException($"{field} cannot be blank.");

    private static bool Matches(string? query, params string[] fields) =>
        string.IsNullOrWhiteSpace(query) ||
        fields.Any(field => field.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));
}

public sealed class InvestigationConflict(string message) : InvalidOperationException(message);
