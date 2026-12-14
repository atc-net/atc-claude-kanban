namespace Atc.Claude.Kanban.Services;

/// <summary>
/// Derives session activity status (thinking/waiting/idle/error) and token usage
/// from JSONL transcript tail reads. Starts with a 32KB read from the end of the file and
/// widens it until it holds a conversation entry (see <see cref="TranscriptTailReader"/>).
/// Cached with 5-second TTL and file modification time validation.
/// </summary>
public sealed class SessionActivityService
{
    private const int TailReadSize = 32768;
    private const double ThinkingThresholdSeconds = 15;
    private const double IdleThresholdSeconds = 60;
    private const string CostStatePrefix = "{\"type\":\"cost-state\"";
    private const string CompactBoundaryMarker = "\"subtype\":\"compact_boundary\"";

    private readonly string claudeDir;
    private readonly IMemoryCache cache;
    private readonly CompactPointTracker compactPointTracker;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionActivityService"/> class.
    /// </summary>
    /// <param name="claudeDir">Path to the ~/.claude directory.</param>
    /// <param name="cache">Memory cache for activity status.</param>
    /// <param name="compactPointTracker">Learns where Claude Code compacts a conversation from the
    /// compactions the usage scans find; a private one is used when none is given.</param>
    public SessionActivityService(
        string claudeDir,
        IMemoryCache cache,
        CompactPointTracker? compactPointTracker = null)
    {
        this.claudeDir = claudeDir;
        this.cache = cache;
        this.compactPointTracker = compactPointTracker ?? new CompactPointTracker();
    }

    /// <summary>
    /// Derives the activity status of a session from the tail of its JSONL transcript.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The activity status string: "thinking", "waiting", "error", or "idle".</returns>
    public async Task<string> GetActivityStatusAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = $"activity:{sessionId}";
        var jsonlPath = FindSessionJsonlPath(sessionId);
        if (jsonlPath is null)
        {
            return "idle";
        }

        DateTime lastModifiedUtc;

        try
        {
            lastModifiedUtc = File.GetLastWriteTimeUtc(jsonlPath);
        }
        catch (IOException)
        {
            return "idle";
        }

        if (cache.TryGetValue(cacheKey, out CachedActivity? cached) &&
            cached is not null &&
            cached.LastModifiedUtc == lastModifiedUtc)
        {
            return cached.Status;
        }

        var status = await DeriveStatusFromTailAsync(jsonlPath, lastModifiedUtc, cancellationToken);
        cache.Set(cacheKey, new CachedActivity(status, lastModifiedUtc), TimeSpan.FromSeconds(5));
        return status;
    }

    /// <summary>
    /// Accumulates token usage from all usage blocks in a session's JSONL transcript.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>Token usage summary, or null if no transcript found.</returns>
    public async Task<SessionTokenUsage?> GetTokenUsageAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        var jsonlPath = FindSessionJsonlPath(sessionId);
        return jsonlPath is null
            ? null
            : await GetTokenUsageForPathAsync(jsonlPath, cancellationToken);
    }

    /// <summary>
    /// Accumulates token usage from an explicit transcript path (used for subagent
    /// transcripts), cached by file modification time.
    /// </summary>
    /// <param name="jsonlPath">Absolute path to the JSONL transcript.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The accumulated token usage (empty when the file cannot be read).</returns>
    public async Task<SessionTokenUsage> GetTokenUsageForPathAsync(
        string jsonlPath,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = $"tokens-path:{jsonlPath}";

        DateTime lastModifiedUtc;

        try
        {
            lastModifiedUtc = File.GetLastWriteTimeUtc(jsonlPath);
        }
        catch (IOException)
        {
            return new SessionTokenUsage();
        }

        if (cache.TryGetValue(cacheKey, out CachedTokenUsage? cached) &&
            cached is not null &&
            cached.LastModifiedUtc == lastModifiedUtc)
        {
            return WithCompactPoint(cached.Usage);
        }

        var compactions = new List<CompactionSample>();
        var usage = await AccumulateTokenUsageAsync(jsonlPath, compactions, cancellationToken);
        compactPointTracker.Record(compactions);
        cache.Set(cacheKey, new CachedTokenUsage(usage, lastModifiedUtc), TimeSpan.FromSeconds(10));
        return WithCompactPoint(usage);
    }

    /// <summary>
    /// Sets the compaction point on every read rather than once per scan: it is learned across
    /// all transcripts, so it can change while this transcript's cached usage stays the same.
    /// </summary>
    private SessionTokenUsage WithCompactPoint(SessionTokenUsage usage)
    {
        usage.CompactAtTokens = compactPointTracker.GetCompactPoint(usage.ContextModel);
        return usage;
    }

    private static async Task<string> DeriveStatusFromTailAsync(
        string filePath,
        DateTime lastModifiedUtc,
        CancellationToken cancellationToken)
    {
        var elapsed = DateTime.UtcNow - lastModifiedUtc;

        // Always read the tail — tool_use waiting uses conversation timestamps, not file mtime.
        // The window widens until it holds a conversation entry: large bookkeeping lines
        // written after the conversation would otherwise leave it empty and read as idle.
        try
        {
            var scanResult = await TranscriptTailReader.ScanAsync(
                filePath,
                TailReadSize,
                ScanLastEntries,
                result => result.LastConversationEntryType is not null,
                cancellationToken);

            return scanResult is null
                ? "idle"
                : DeriveStatus(scanResult, elapsed.TotalSeconds);
        }
        catch (IOException)
        {
            return "idle";
        }
    }

    /// <summary>
    /// Derives status from the last few JSONL entries using elapsed time and content types.
    /// Only conversation and progress entries are considered; bookkeeping entries written
    /// after a turn are skipped so they cannot mask an active session.
    /// </summary>
    /// <param name="tail">The raw tail content from the JSONL file.</param>
    /// <param name="elapsedSeconds">Seconds since the file was last modified.</param>
    /// <returns>Activity status string.</returns>
    internal static string DeriveStatusFromEntries(
        string tail,
        double elapsedSeconds)
        => DeriveStatus(ScanLastEntries(tail), elapsedSeconds);

    /// <summary>
    /// Combines a status derived from the transcript with the status Claude Code records for a
    /// running session in its live-session registry (<c>~/.claude/sessions/{pid}.json</c>).
    /// The registry uses Claude Code's own session states (busy, waiting, idle), so it knows a
    /// turn is in progress even when the transcript cannot tell: a tool call still running looks
    /// exactly like one waiting for permission (a tool_use with no result yet), and a long model
    /// response leaves the transcript quiet past the idle window. Only an error comes from the
    /// transcript alone; for an idle session the transcript still tells a just-finished answer
    /// (waiting) apart from a quiet one.
    /// </summary>
    /// <param name="transcriptStatus">The status derived from the transcript tail.</param>
    /// <param name="registryStatus">The registry's <c>status</c> value: "busy", "waiting" or "idle".</param>
    /// <returns>The status to show.</returns>
    internal static string ApplyRegistryStatus(
        string transcriptStatus,
        string? registryStatus)
    {
        if (string.Equals(transcriptStatus, "error", StringComparison.Ordinal))
        {
            return transcriptStatus;
        }

        return registryStatus switch
        {
            "busy" => "thinking",
            "waiting" => "waiting",
            "idle" => string.Equals(transcriptStatus, "thinking", StringComparison.Ordinal) ? "idle" : transcriptStatus,
            _ => transcriptStatus,
        };
    }

    private static string DeriveStatus(
        ScanResult scanResult,
        double elapsedSeconds)
    {
        if (scanResult.HasError)
        {
            return "error";
        }

        // tool_use with no user response = waiting for permission.
        // Uses the conversation entry's own timestamp (not file mtime) because hooks keep touching the file.
        if (string.Equals(scanResult.LastConversationEntryType, "assistant", StringComparison.Ordinal) &&
            scanResult.LastConversationContentTypes.Contains("tool_use", StringComparer.Ordinal))
        {
            var conversationElapsed = GetConversationElapsed(scanResult.LastConversationTimestamp);
            if (conversationElapsed >= ThinkingThresholdSeconds)
            {
                return "waiting";
            }
        }

        if (elapsedSeconds > IdleThresholdSeconds)
        {
            return "idle";
        }

        // Work in flight stays live for the whole idle window. A model turn routinely
        // pauses longer than the thinking threshold between transcript writes, and the
        // frontend polls activity on a similar interval, so classifying only inside the
        // shorter window made a busy session flicker to idle between its own writes.
        if (string.Equals(scanResult.LastEntryType, "progress", StringComparison.Ordinal) ||
            string.Equals(scanResult.LastEntryType, "user", StringComparison.Ordinal))
        {
            return "thinking";
        }

        if (string.Equals(scanResult.LastEntryType, "assistant", StringComparison.Ordinal))
        {
            if (scanResult.LastContentTypes.Contains("tool_use", StringComparer.Ordinal) ||
                scanResult.LastContentTypes.Contains("thinking", StringComparer.Ordinal))
            {
                return "thinking";
            }

            // A finished answer is only worth flagging briefly. After that the session has
            // simply gone quiet waiting for the user, which is not an activity state.
            if (scanResult.LastContentTypes.Contains("text", StringComparer.Ordinal) &&
                elapsedSeconds < ThinkingThresholdSeconds)
            {
                return "waiting";
            }
        }

        return "idle";
    }

    /// <summary>
    /// Returns whether an entry type carries an activity signal. Claude Code appends
    /// bookkeeping entries after a turn — attachments, titles, mode and permission
    /// markers — so the last line of a live transcript is almost never a conversation
    /// entry. Only the types listed here may decide status; anything unrecognised is
    /// skipped rather than read as a session that has stopped.
    /// </summary>
    /// <param name="entryType">The JSONL entry's type field.</param>
    /// <returns><see langword="true"/> when the entry type carries an activity signal.</returns>
    private static bool IsStatusSignalType(string entryType)
        => string.Equals(entryType, "assistant", StringComparison.Ordinal) ||
           string.Equals(entryType, "user", StringComparison.Ordinal) ||
           string.Equals(entryType, "progress", StringComparison.Ordinal);

    private static ScanResult ScanLastEntries(string tail)
    {
        var lines = tail.Split('\n');
        string? lastEntryType = null;
        var lastContentTypes = new List<string>();
        string? lastConversationEntryType = null;
        var lastConversationContentTypes = new List<string>();
        string? lastConversationTimestamp = null;
        var hasRecentError = false;

        for (var i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line[0] != '{' || TranscriptTailReader.IsBookkeepingLine(line))
            {
                continue;
            }

            var shouldStop = ClassifyEntry(
                line,
                ref lastEntryType,
                lastContentTypes,
                ref lastConversationEntryType,
                lastConversationContentTypes,
                ref lastConversationTimestamp,
                ref hasRecentError);

            if (shouldStop)
            {
                break;
            }
        }

        return new ScanResult(
            lastEntryType,
            lastContentTypes,
            lastConversationEntryType,
            lastConversationContentTypes,
            lastConversationTimestamp,
            hasRecentError);
    }

    /// <summary>
    /// Classifies a JSONL line, updating scan state. Returns true when scanning should stop.
    /// </summary>
    private static bool ClassifyEntry(
        string line,
        ref string? lastEntryType,
        List<string> lastContentTypes,
        ref string? lastConversationEntryType,
        List<string> lastConversationContentTypes,
        ref string? lastConversationTimestamp,
        ref bool hasRecentError)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            var entryType = root.TryGetProperty("type", out var typeEl)
                ? typeEl.GetString()
                : null;

            if (entryType is null)
            {
                return false;
            }

            if (string.Equals(entryType, "error", StringComparison.Ordinal))
            {
                hasRecentError = true;
            }

            if (lastEntryType is null && IsStatusSignalType(entryType))
            {
                lastEntryType = entryType;
                ExtractContentTypes(root, entryType, lastContentTypes);
            }

            if (lastConversationEntryType is null &&
                (string.Equals(entryType, "assistant", StringComparison.Ordinal) ||
                 string.Equals(entryType, "user", StringComparison.Ordinal)))
            {
                lastConversationEntryType = entryType;
                ExtractContentTypes(root, entryType, lastConversationContentTypes);

                if (root.TryGetProperty("timestamp", out var tsEl) &&
                    tsEl.ValueKind == JsonValueKind.String)
                {
                    lastConversationTimestamp = tsEl.GetString();
                }

                return true;
            }
        }
        catch (JsonException)
        {
            // Skip partial/malformed lines
        }

        return false;
    }

    private static double GetConversationElapsed(string? timestamp)
    {
        if (timestamp is null)
        {
            return 0;
        }

        if (!DateTime.TryParse(
                timestamp,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            return 0;
        }

        return (DateTime.UtcNow - parsed).TotalSeconds;
    }

    private sealed record ScanResult(
        string? LastEntryType,
        List<string> LastContentTypes,
        string? LastConversationEntryType,
        List<string> LastConversationContentTypes,
        string? LastConversationTimestamp,
        bool HasError);

    private static void ExtractContentTypes(
        JsonElement root,
        string entryType,
        List<string> contentTypes)
    {
        if (!string.Equals(entryType, "assistant", StringComparison.Ordinal))
        {
            return;
        }

        if (!root.TryGetProperty("message", out var msgEl) ||
            !msgEl.TryGetProperty("content", out var contentEl) ||
            contentEl.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var block in contentEl.EnumerateArray())
        {
            if (block.TryGetProperty("type", out var bt))
            {
                var blockType = bt.GetString();
                if (blockType is not null)
                {
                    contentTypes.Add(blockType);
                }
            }
        }
    }

    private static async Task<SessionTokenUsage> AccumulateTokenUsageAsync(
        string filePath,
        List<CompactionSample> compactions,
        CancellationToken cancellationToken)
    {
        var perModel = new Dictionary<string, ModelAccumulator>(StringComparer.Ordinal);
        var seenMessageIds = new HashSet<string>(StringComparer.Ordinal);
        var latestTurn = new LatestTurn();
        string? lastCostStateLine = null;

        try
        {
            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var line = await reader.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    break;
                }

                if (line.Length == 0 || line[0] != '{')
                {
                    continue;
                }

                lastCostStateLine = ScanUsageLine(line, lastCostStateLine, perModel, seenMessageIds, latestTurn, compactions);
            }
        }
        catch (IOException)
        {
            // Return what we have
        }

        var usage = BuildUsage(perModel, latestTurn.ContextTokens);
        usage.ContextModel = latestTurn.Model;
        usage.ContextWindowTokens = ContextWindowResolver.GetWindowTokens(latestTurn.Model, latestTurn.ContextTokens);
        usage.RecordedCostUsd = ReadRecordedCost(lastCostStateLine);
        return usage;
    }

    /// <summary>
    /// Applies one transcript line to the usage scan and returns the <c>cost-state</c> line that
    /// still holds after it.
    /// </summary>
    private static string? ScanUsageLine(
        string line,
        string? lastCostStateLine,
        Dictionary<string, ModelAccumulator> perModel,
        HashSet<string> seenMessageIds,
        LatestTurn latestTurn,
        List<CompactionSample> compactions)
    {
        // Claude Code rewrites its running session cost as it goes; the last entry wins
        if (line.StartsWith(CostStatePrefix, StringComparison.Ordinal))
        {
            return line;
        }

        // A compaction entry has no usage block, so it must be caught before the check below.
        // The marker can also appear in a message that quotes one, which still counts below.
        if (line.Contains(CompactBoundaryMarker, StringComparison.Ordinal) &&
            TryReadCompaction(line, latestTurn.Model, compactions))
        {
            return lastCostStateLine;
        }

        // Quick check: skip lines without "usage" to avoid parsing every line
        if (!line.Contains("\"usage\"", StringComparison.Ordinal))
        {
            return lastCostStateLine;
        }

        // A cost-state is written when a run ends or pauses, so a session resumed after one
        // bills turns it does not cover; only a cost-state that no billed turn follows holds.
        return AccumulateFromLine(line, perModel, seenMessageIds, latestTurn)
            ? null
            : lastCostStateLine;
    }

    /// <summary>
    /// Reads the session cost from a <c>cost-state</c> entry. Returns null when there is no
    /// entry, it cannot be parsed, it has no total, or it says a model's cost is unknown (its
    /// total would then leave that model out).
    /// </summary>
    /// <param name="costStateLine">The transcript's last <c>cost-state</c> line, if any.</param>
    /// <returns>The recorded total in USD, or null.</returns>
    internal static double? ReadRecordedCost(string? costStateLine)
    {
        if (costStateLine is null)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(costStateLine);
            var root = doc.RootElement;

            if (root.TryGetProperty("hasUnknownModelCost", out var unknownEl) &&
                unknownEl.ValueKind == JsonValueKind.True)
            {
                return null;
            }

            if (!root.TryGetProperty("totalCostUSD", out var totalEl) ||
                totalEl.ValueKind != JsonValueKind.Number)
            {
                return null;
            }

            var total = totalEl.GetDouble();
            return total >= 0 ? total : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static SessionTokenUsage BuildUsage(
        Dictionary<string, ModelAccumulator> perModel,
        long contextTokens)
    {
        var usage = new SessionTokenUsage { ContextTokens = contextTokens };

        var models = new List<ModelUsage>();
        string? dominantModel = null;
        long dominantTokens = -1;

        foreach (var (model, accumulator) in perModel)
        {
            usage.InputTokens += accumulator.InputTokens;
            usage.OutputTokens += accumulator.OutputTokens;
            usage.CacheCreationTokens += accumulator.CacheCreationTokens;
            usage.CacheReadTokens += accumulator.CacheReadTokens;

            var modelName = model.Length == 0 ? null : model;
            var modelTokens = accumulator.TotalTokens;
            var modelCost = TokenCostCalculator.Calculate(
                accumulator.InputTokens,
                accumulator.OutputTokens,
                accumulator.CacheCreationTokens - accumulator.CacheWrite1hTokens,
                accumulator.CacheWrite1hTokens,
                accumulator.CacheReadTokens,
                modelName);

            usage.CostUsd += modelCost;
            models.Add(new ModelUsage(
                modelName,
                accumulator.InputTokens,
                accumulator.OutputTokens,
                accumulator.CacheCreationTokens,
                accumulator.CacheReadTokens,
                modelTokens,
                modelCost));

            if (modelTokens > dominantTokens)
            {
                dominantTokens = modelTokens;
                dominantModel = modelName;
            }
        }

        usage.Model = dominantModel;
        usage.Models = models
            .Where(static model => model.TotalTokens > 0)
            .OrderByDescending(static model => model.TotalTokens)
            .ToList();

        return usage;
    }

    /// <summary>
    /// Adds a line's usage block to its model's totals, once per message id, and tracks the
    /// latest turn's context. Returns true when the line added billed tokens.
    /// </summary>
    private static bool AccumulateFromLine(
        string line,
        Dictionary<string, ModelAccumulator> perModel,
        HashSet<string> seenMessageIds,
        LatestTurn latestTurn)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            if (!root.TryGetProperty("message", out var msgEl))
            {
                return false;
            }

            if (IsDuplicateMessage(msgEl, seenMessageIds) ||
                !msgEl.TryGetProperty("usage", out var usageEl))
            {
                return false;
            }

            var model = msgEl.TryGetProperty("model", out var modelEl) &&
                        modelEl.ValueKind == JsonValueKind.String
                            ? modelEl.GetString() ?? string.Empty
                            : string.Empty;

            var blockInput = ReadLong(usageEl, "input_tokens");
            var blockOutput = ReadLong(usageEl, "output_tokens");
            var blockCacheCreation = ReadLong(usageEl, "cache_creation_input_tokens");
            var blockCacheRead = ReadLong(usageEl, "cache_read_input_tokens");

            var blockCacheWrite1h = ReadOneHourCacheWrite(usageEl, blockCacheCreation);

            // One message can span several API requests ("iterations"); the top-level input/output
            // reflect only the last, so they are summed. Cache read/creation are per-message.
            var (countedInput, countedOutput) = SumIterationsOrDefault(usageEl, blockInput, blockOutput);

            var accumulator = GetOrAddAccumulator(perModel, model);

            accumulator.InputTokens += countedInput;
            accumulator.OutputTokens += countedOutput;
            accumulator.CacheCreationTokens += blockCacheCreation;
            accumulator.CacheWrite1hTokens += blockCacheWrite1h;
            accumulator.CacheReadTokens += blockCacheRead;

            // Context size of a turn = its prompt tokens (input + cache) for a single
            // request — use the top-level values (not the iteration sum) so the bar
            // reflects the current window, not the cumulative billed input.
            var blockContext = blockInput + blockCacheRead + blockCacheCreation;
            if (blockContext > 0)
            {
                latestTurn.ContextTokens = blockContext;
                latestTurn.Model = model.Length == 0 ? null : model;
            }

            return countedInput + countedOutput + blockCacheCreation + blockCacheRead > 0;
        }
        catch (JsonException)
        {
            // Skip malformed lines
            return false;
        }
    }

    private static ModelAccumulator GetOrAddAccumulator(
        Dictionary<string, ModelAccumulator> perModel,
        string model)
    {
        if (!perModel.TryGetValue(model, out var accumulator))
        {
            accumulator = new ModelAccumulator();
            perModel[model] = accumulator;
        }

        return accumulator;
    }

    /// <summary>
    /// Returns the part of a usage block's cache creation that went to the one-hour cache. The
    /// flat <c>cache_creation_input_tokens</c> covers both lifetimes, and the nested
    /// <c>cache_creation</c> split says how much of it was a one-hour write, which costs more.
    /// Whatever the split does not account for, including all of it when there is no split,
    /// is priced as a five-minute write.
    /// </summary>
    private static long ReadOneHourCacheWrite(
        JsonElement usageEl,
        long flatCacheCreation)
    {
        if (!usageEl.TryGetProperty("cache_creation", out var cacheCreationEl) ||
            cacheCreationEl.ValueKind != JsonValueKind.Object)
        {
            return 0;
        }

        return System.Math.Min(ReadLong(cacheCreationEl, "ephemeral_1h_input_tokens"), flatCacheCreation);
    }

    /// <summary>
    /// Returns true when the message has already been counted. A multi-block assistant
    /// turn is written as several JSONL lines that all repeat the same message.id and
    /// usage object; each unique id must be counted once to avoid inflating totals.
    /// </summary>
    private static bool IsDuplicateMessage(
        JsonElement msgEl,
        HashSet<string> seenMessageIds)
        => msgEl.TryGetProperty("id", out var idEl) &&
           idEl.ValueKind == JsonValueKind.String &&
           idEl.GetString() is { Length: > 0 } messageId &&
           !seenMessageIds.Add(messageId);

    /// <summary>
    /// Sums input/output tokens across a usage block's nested "iterations" array
    /// (each iteration is one internal API request). Falls back to the supplied
    /// top-level values when there is no multi-iteration array.
    /// </summary>
    private static (long Input, long Output) SumIterationsOrDefault(
        JsonElement usageEl,
        long topLevelInput,
        long topLevelOutput)
    {
        if (!usageEl.TryGetProperty("iterations", out var iterationsEl) ||
            iterationsEl.ValueKind != JsonValueKind.Array ||
            iterationsEl.GetArrayLength() <= 1)
        {
            return (topLevelInput, topLevelOutput);
        }

        long input = 0;
        long output = 0;

        foreach (var iteration in iterationsEl.EnumerateArray())
        {
            input += ReadLong(iteration, "input_tokens");
            output += ReadLong(iteration, "output_tokens");
        }

        return (input, output);
    }

    /// <summary>
    /// Reads an automatic compaction from a <c>compact_boundary</c> entry and adds it to
    /// <paramref name="compactions"/>, attributed to the model of the turn before it. A boundary
    /// with no turn before it (the head of a successor transcript) is not added: its model is
    /// unknown, and the transcript it was copied from records it with one.
    /// </summary>
    /// <param name="line">A line holding the <c>compact_boundary</c> marker.</param>
    /// <param name="model">The model of the latest turn so far, or null.</param>
    /// <param name="compactions">Receives the compaction.</param>
    /// <returns>True when the line is a compaction entry, whether or not it was added.</returns>
    internal static bool TryReadCompaction(
        string line,
        string? model,
        List<CompactionSample> compactions)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            if (!root.TryGetProperty("subtype", out var subtypeEl) ||
                !subtypeEl.ValueEquals("compact_boundary"))
            {
                return false;
            }

            if (model is null ||
                !root.TryGetProperty("compactMetadata", out var metadataEl) ||
                metadataEl.ValueKind != JsonValueKind.Object ||
                !metadataEl.TryGetProperty("trigger", out var triggerEl) ||
                !triggerEl.ValueEquals("auto") ||
                !root.TryGetProperty("timestamp", out var timestampEl) ||
                !timestampEl.TryGetDateTimeOffset(out var timestamp))
            {
                return true;
            }

            var preTokens = ReadLong(metadataEl, "preTokens");
            if (preTokens <= 0)
            {
                return true;
            }

            var key = string.Create(CultureInfo.InvariantCulture, $"{timestamp:O}|{preTokens}");

            if (root.TryGetProperty("uuid", out var uuidEl) &&
                uuidEl.ValueKind == JsonValueKind.String &&
                uuidEl.GetString() is { Length: > 0 } uuid)
            {
                key = uuid;
            }

            compactions.Add(new CompactionSample(key, model, timestamp, preTokens));
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// The latest turn seen while scanning a transcript: its prompt size and its model.
    /// </summary>
    private sealed class LatestTurn
    {
        public long ContextTokens { get; set; }

        public string? Model { get; set; }
    }

    private sealed class ModelAccumulator
    {
        public long InputTokens { get; set; }

        public long OutputTokens { get; set; }

        public long CacheCreationTokens { get; set; }

        public long CacheWrite1hTokens { get; set; }

        public long CacheReadTokens { get; set; }

        public long TotalTokens
            => InputTokens + OutputTokens + CacheCreationTokens + CacheReadTokens;
    }

    private static long ReadLong(
        JsonElement element,
        string propertyName)
        => element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt64()
            : 0;

    /// <summary>
    /// Returns the last-write time of a session's transcript, or <see langword="null"/>
    /// when the session has no transcript on disk.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <returns>The transcript's last-write time in UTC, or null when it cannot be read.</returns>
    public DateTime? TryGetTranscriptLastWriteUtc(string sessionId)
    {
        var jsonlPath = FindSessionJsonlPath(sessionId);
        if (jsonlPath is null)
        {
            return null;
        }

        try
        {
            return File.GetLastWriteTimeUtc(jsonlPath);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Returns whether a session's transcript records a successful TaskCreate issued after the
    /// given time. A task list directory changes whenever a task is created in it, so a create
    /// issued after the directory last changed went to a different list. The transcript is
    /// scanned backwards and stops at the first entry older than <paramref name="afterUtc"/>; the
    /// result is cached per transcript, and a grown transcript only has its new part scanned.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="afterUtc">Only creates issued after this time count.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns><c>true</c> when such a create exists; otherwise <c>false</c>.</returns>
    public async Task<bool> HasTaskCreateAfterAsync(
        string sessionId,
        DateTime afterUtc,
        CancellationToken cancellationToken = default)
    {
        var jsonlPath = FindSessionJsonlPath(sessionId);
        if (jsonlPath is null)
        {
            return false;
        }

        var cacheKey = $"task-create:{jsonlPath}";
        var floor = 0L;

        if (cache.TryGetValue(cacheKey, out CachedTaskCreateScan? cached) &&
            cached is not null &&
            cached.AfterUtc == afterUtc)
        {
            if (cached.Found)
            {
                return true;
            }

            floor = cached.ScannedLength;
        }

        try
        {
            var (found, scannedLength) = await ScanForTaskCreateAfterAsync(jsonlPath, floor, afterUtc, cancellationToken);
            cache.Set(cacheKey, new CachedTaskCreateScan(afterUtc, scannedLength, found), TimeSpan.FromMinutes(10));
            return found;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Scans a transcript backwards from its last complete line down to <paramref name="floor"/>,
    /// returning whether a successful TaskCreate issued after <paramref name="afterUtc"/> was
    /// found and the offset up to which the transcript has now been covered. A tool result comes
    /// after its tool_use, so success is collected first and matched when the call is reached.
    /// </summary>
    private static async Task<(bool Found, long ScannedLength)> ScanForTaskCreateAfterAsync(
        string filePath,
        long floor,
        DateTime afterUtc,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var position = stream.Length;

        // A transcript trimmed in place (CLAUDE_CODE_TRANSCRIPT_LOCAL_GC) is shorter than the
        // floor an earlier scan left; what it holds now was never scanned, so start over.
        if (position < floor)
        {
            floor = 0;
        }

        var scannedLength = -1L;
        var succeededIds = new HashSet<string>(StringComparer.Ordinal);
        var carry = Array.Empty<byte>();

        while (position > floor)
        {
            var size = (int)System.Math.Min(TailReadSize, position - floor);
            position -= size;
            stream.Seek(position, SeekOrigin.Begin);

            var buffer = new byte[size + carry.Length];
            await stream.ReadExactlyAsync(buffer.AsMemory(0, size), cancellationToken);
            carry.CopyTo(buffer, size);

            var end = buffer.Length;

            for (var i = buffer.Length - 1; i >= 0; i--)
            {
                if (buffer[i] != (byte)'\n')
                {
                    continue;
                }

                // The text after the transcript's last newline may be a line still being written
                if (scannedLength < 0)
                {
                    scannedLength = position + i + 1;
                }
                else if (InspectForTaskCreate(buffer.AsSpan(i + 1, end - i - 1), afterUtc, succeededIds) is { } verdict)
                {
                    return (verdict, scannedLength);
                }

                end = i;
            }

            carry = buffer[..end];
        }

        // The region's first line starts at the floor, which is always a line boundary
        if (scannedLength >= 0 && InspectForTaskCreate(carry, afterUtc, succeededIds) is { } firstVerdict)
        {
            return (firstVerdict, scannedLength);
        }

        return (false, scannedLength < 0 ? floor : scannedLength);
    }

    /// <summary>
    /// Inspects one transcript line: <c>false</c> once the line is older than
    /// <paramref name="afterUtc"/> (the scan can stop), <c>true</c> for a TaskCreate call whose
    /// result succeeded, and null to keep scanning.
    /// </summary>
    private static bool? InspectForTaskCreate(
        ReadOnlySpan<byte> line,
        DateTime afterUtc,
        HashSet<string> succeededIds)
    {
        if (line.IsEmpty || line[0] != (byte)'{')
        {
            return null;
        }

        try
        {
            var reader = new Utf8JsonReader(line);
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (!root.TryGetProperty("timestamp", out var timestampElement) ||
                !timestampElement.TryGetDateTime(out var timestamp))
            {
                return null;
            }

            if (timestamp.ToUniversalTime() <= afterUtc)
            {
                return false;
            }

            if (!root.TryGetProperty("message", out var message) ||
                !message.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var createSucceeded = root.TryGetProperty("toolUseResult", out var toolUseResult) &&
                                  toolUseResult.ValueKind == JsonValueKind.Object &&
                                  toolUseResult.TryGetProperty("task", out _);

            foreach (var block in content.EnumerateArray())
            {
                var blockType = block.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : null;
                if (createSucceeded &&
                    blockType == "tool_result" &&
                    block.TryGetProperty("tool_use_id", out var resultId) &&
                    resultId.GetString() is { } id)
                {
                    succeededIds.Add(id);
                }
                else if (blockType == "tool_use" &&
                         block.TryGetProperty("name", out var name) &&
                         name.GetString() == "TaskCreate" &&
                         block.TryGetProperty("id", out var useId) &&
                         useId.GetString() is { } toolUseId &&
                         succeededIds.Contains(toolUseId))
                {
                    return true;
                }
            }
        }
        catch (JsonException)
        {
            // A malformed line carries no evidence either way
        }

        return null;
    }

    private string? FindSessionJsonlPath(string sessionId)
    {
        var projectsDir = Path.Combine(claudeDir, "projects");
        if (!Directory.Exists(projectsDir))
        {
            return null;
        }

        foreach (var hashDir in Directory.GetDirectories(projectsDir))
        {
            var jsonlFile = Path.Combine(hashDir, $"{sessionId}.jsonl");
            if (File.Exists(jsonlFile))
            {
                return jsonlFile;
            }
        }

        return null;
    }

    private sealed record CachedActivity(
        string Status,
        DateTime LastModifiedUtc);

    private sealed record CachedTokenUsage(
        SessionTokenUsage Usage,
        DateTime LastModifiedUtc);

    private sealed record CachedTaskCreateScan(
        DateTime AfterUtc,
        long ScannedLength,
        bool Found);
}