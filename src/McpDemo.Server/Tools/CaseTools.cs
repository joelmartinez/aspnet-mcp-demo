using System.ComponentModel;
using McpDemo.Server.Auth;
using McpDemo.Server.Data;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace McpDemo.Server.Tools;

[McpServerToolType]
public sealed class CaseTools(IHttpContextAccessor http, CaseStore cases)
{
    [McpServerTool(Name = "get_case", ReadOnly = true), Description("Gets your assigned support case and its current investigation file. Omit caseId to discover your case.")]
    public CaseView GetCase([Description("The assigned case ID, if known.")] string? caseId = null)
    {
        SupportCase supportCase = Get(DemoScopes.Read, caseId);
        return new(supportCase.Record, supportCase.Investigation);
    }

    [McpServerTool(Name = "search_case_timeline", ReadOnly = true), Description("Searches events for your case in chronological order. An empty query returns every event.")]
    public IEnumerable<CaseEvent> SearchTimeline(string caseId, string? query = null) =>
        Get(DemoScopes.Read, caseId, requireId: true).SearchTimeline(query);

    [McpServerTool(Name = "search_knowledge_base", ReadOnly = true), Description("Searches your case's knowledge base by free text. An empty query returns all articles.")]
    public IEnumerable<KnowledgeArticle> SearchKnowledgeBase(string caseId, string? query = null) =>
        Get(DemoScopes.Read, caseId, requireId: true).SearchKnowledgeBase(query);

    [McpServerTool(Name = "get_knowledge_article", ReadOnly = true), Description("Gets a knowledge article and its guidance by article ID.")]
    public KnowledgeArticle GetKnowledgeArticle(string caseId, string articleId) =>
        Get(DemoScopes.Read, caseId, requireId: true).GetKnowledgeArticle(articleId)
        ?? throw new McpException("Knowledge article not found.");

    [McpServerTool(Name = "append_finding"), Description("Adds an evidence-based finding to your investigation file and returns the updated file.")]
    public InvestigationFile AppendFinding(string caseId, [Description("Finding text, including relevant evidence or event IDs.")] string text) =>
        Update(caseId, supportCase => supportCase.AppendFinding(text));

    [McpServerTool(Name = "set_investigation_summary"), Description("Replaces the current assessment and returns the updated investigation file.")]
    public InvestigationFile SetSummary(string caseId, [Description("Current assessment, including any unresolved questions.")] string summary) =>
        Update(caseId, supportCase => supportCase.SetSummary(summary));

    [McpServerTool(Name = "complete_investigation"), Description("Marks the investigation complete after a finding and an assessment have been recorded. Completed files cannot be edited.")]
    public InvestigationFile Complete(string caseId) => Update(caseId, supportCase => supportCase.Complete());

    private SupportCase Get(string scope, string? caseId, bool requireId = false)
    {
        var user = http.HttpContext?.User ?? throw new InvalidOperationException("No authenticated caller.");
        if (!ScopeChecks.HasScope(user, scope))
        {
            throw new McpException($"This tool requires the '{scope}' scope.");
        }
        if (requireId && string.IsNullOrWhiteSpace(caseId))
        {
            throw new McpException("A case ID is required.");
        }
        return cases.Find(ScopeChecks.UserName(user), caseId) ?? throw new McpException("Case not found.");
    }

    private InvestigationFile Update(string caseId, Func<SupportCase, InvestigationFile> change)
    {
        SupportCase supportCase = Get(DemoScopes.Artifacts, caseId, requireId: true);
        try
        {
            return change(supportCase);
        }
        catch (Exception ex) when (ex is InvestigationConflict or ArgumentException)
        {
            throw new McpException(ex.Message);
        }
    }
}
