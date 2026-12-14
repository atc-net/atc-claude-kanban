namespace Atc.Claude.Kanban.Helpers;

/// <summary>
/// Resolves a model's context-window size from its id. Transcripts do not record the window, so
/// it is looked up from the models Anthropic lists (models overview, checked 2026-12-14).
/// </summary>
/// <remarks>
/// Every current model, and every Opus and Sonnet since 4.6, has a 1M window, so 1M is the
/// answer for any Claude id this table does not name, as it is in Claude Code. Only the older
/// models with a 200K window are listed. Opus 4 and Sonnet 4 are keyed on their dated ids, so a
/// later 4.x id cannot match them and fall back to 200K.
/// </remarks>
public static class ContextWindowResolver
{
    /// <summary>
    /// The 1M-token window of every current model.
    /// </summary>
    public const long OneMillionTokens = 1_000_000;

    /// <summary>
    /// The 200K-token window of the older models.
    /// </summary>
    public const long TwoHundredThousandTokens = 200_000;

    /// <summary>
    /// Fragments of the ids of the models with a 200K window.
    /// </summary>
    private static readonly string[] TwoHundredThousandModels =
    [
        "opus-4-5",
        "opus-4-1",
        "opus-4-2025",
        "sonnet-4-5",
        "sonnet-4-2025",
        "haiku-4-5",
        "claude-3",
    ];

    /// <summary>
    /// Returns the context-window size, in tokens, of the model that sent the latest turn.
    /// </summary>
    /// <param name="model">The model id of the latest turn, or null when it is unknown.</param>
    /// <param name="contextTokens">The latest turn's prompt size. A context larger than the window
    /// the id suggests can only come from a 1M window, so it promotes the result to 1M.</param>
    /// <returns>The window size in tokens.</returns>
    public static long GetWindowTokens(
        string? model,
        long contextTokens)
    {
        var window = ResolveFromModel(model);
        return contextTokens > window
            ? OneMillionTokens
            : window;
    }

    private static long ResolveFromModel(string? model)
    {
        if (string.IsNullOrEmpty(model))
        {
            return TwoHundredThousandTokens;
        }

        if (TwoHundredThousandModels.Any(fragment => model.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
        {
            return TwoHundredThousandTokens;
        }

        return model.Contains("claude", StringComparison.OrdinalIgnoreCase)
            ? OneMillionTokens
            : TwoHundredThousandTokens;
    }
}