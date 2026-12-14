namespace Atc.Claude.Kanban.Contracts.Responses;

/// <summary>
/// Per-participant token/cost breakdown for a session: the lead session plus each
/// subagent, alongside the current context size and overall totals. When Claude Code
/// recorded the session's cost itself, the total is that figure and
/// <c>CostIsRecorded</c> is true; otherwise it is the sum of the participant estimates.
/// The context fields describe the lead session's latest turn: its size, its model's
/// window and, once learned, where Claude Code compacts it by itself.
/// </summary>
public sealed record UsageResponse(
    [property: JsonPropertyName("sessionId")] string SessionId,
    [property: JsonPropertyName("contextTokens")] long ContextTokens,
    [property: JsonPropertyName("rows")] IReadOnlyList<UsageRow> Rows,
    [property: JsonPropertyName("totalTokens")] long TotalTokens,
    [property: JsonPropertyName("totalCostUsd")] double TotalCostUsd,
    [property: JsonPropertyName("costIsRecorded")] bool CostIsRecorded = false,
    [property: JsonPropertyName("contextWindowTokens")] long ContextWindowTokens = 0,
    [property: JsonPropertyName("compactAtTokens")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    long? CompactAtTokens = null);