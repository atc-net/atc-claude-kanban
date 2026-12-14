namespace Atc.Claude.Kanban.Services;

/// <summary>
/// Builds a per-participant token/cost breakdown for a session: the lead session
/// plus each of its subagents, alongside the current context size.
/// </summary>
public sealed class UsageService
{
    /// <summary>
    /// The label of the row that carries the part of Claude Code's recorded cost no
    /// transcript accounts for.
    /// </summary>
    public const string OtherCallsLabel = "Other calls (titles, compaction, …)";

    /// <summary>
    /// The smallest difference worth a row: below half a cent it would display as $0.00.
    /// </summary>
    private const double MinimumOtherCallsCost = 0.005;

    private readonly SessionActivityService activityService;
    private readonly SubagentService subagentService;

    /// <summary>
    /// Initializes a new instance of the <see cref="UsageService"/> class.
    /// </summary>
    /// <param name="activityService">Service that accumulates token usage from transcripts.</param>
    /// <param name="subagentService">Service that lists a session's subagents.</param>
    public UsageService(
        SessionActivityService activityService,
        SubagentService subagentService)
    {
        this.activityService = activityService;
        this.subagentService = subagentService;
    }

    /// <summary>
    /// Returns the token/cost breakdown for a session, or null when the session
    /// transcript cannot be found.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The usage breakdown, or null.</returns>
    public async Task<UsageResponse?> GetUsageAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        var lead = await activityService.GetTokenUsageAsync(sessionId, cancellationToken);
        if (lead is null)
        {
            return null;
        }

        var rows = new List<UsageRow> { ToRow("Session", "session", lead, null, null, null) };

        var subagents = await subagentService.GetSubagentsForSessionAsync(sessionId, cancellationToken);
        foreach (var agent in subagents)
        {
            if (string.IsNullOrEmpty(agent.TranscriptPath))
            {
                continue;
            }

            var usage = await activityService.GetTokenUsageForPathAsync(agent.TranscriptPath, cancellationToken);
            var label = agent.AgentName ?? agent.Slug ?? agent.AgentId;
            rows.Add(ToRow(label, "agent", usage, agent.Model, agent.ToolUses, agent.DurationMs, agent.WorkflowRunId));
        }

        long totalTokens = 0;
        double totalCost = 0;

        foreach (var row in rows)
        {
            totalTokens += row.TotalTokens;
            totalCost += row.CostUsd;
        }

        if (lead.RecordedCostUsd is not { } recordedCost)
        {
            return ToResponse(sessionId, lead, rows, totalTokens, totalCost, costIsRecorded: false);
        }

        // Claude Code's own figure already includes every subagent, so it replaces the sum
        // rather than adding to it. What it covers beyond the transcripts (title generation,
        // compaction and other side calls) gets a row of its own so the column adds up.
        var otherCost = recordedCost - totalCost;
        if (otherCost >= MinimumOtherCallsCost)
        {
            rows.Add(new UsageRow(OtherCallsLabel, "other", Model: null, TotalTokens: 0, otherCost, Models: []));
        }

        return ToResponse(sessionId, lead, rows, totalTokens, recordedCost, costIsRecorded: true);
    }

    private static UsageResponse ToResponse(
        string sessionId,
        SessionTokenUsage lead,
        List<UsageRow> rows,
        long totalTokens,
        double totalCost,
        bool costIsRecorded)
        => new(
            sessionId,
            lead.ContextTokens,
            rows,
            totalTokens,
            totalCost,
            costIsRecorded,
            lead.ContextWindowTokens,
            lead.CompactAtTokens);

    private static UsageRow ToRow(
        string label,
        string kind,
        SessionTokenUsage usage,
        string? fallbackModel,
        int? toolUses,
        long? durationMs,
        string? workflowRunId = null)
        => new(label, kind, usage.Model ?? fallbackModel, usage.TotalTokens, usage.CostUsd, usage.Models, toolUses, durationMs, workflowRunId);
}