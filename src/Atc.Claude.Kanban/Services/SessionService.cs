namespace Atc.Claude.Kanban.Services;

/// <summary>
/// Discovers Claude Code sessions from ~/.claude/tasks/ and enriches them
/// with metadata from sessions-index.json, team configs, and subagent counts.
/// Uses <see cref="IMemoryCache"/> with 10-second TTL to avoid excessive disk reads.
/// </summary>
public sealed class SessionService
{
    private const int MetadataTailReadSize = 16384;

    // Claude Code re-appends its title lines as a session runs, so the latest one always
    // sits within this many bytes of the end; the tail read widens this far to find it.
    private const int TitleTailReadSize = 65536;

    // A resumed session keeps writing to its original self-team's task list; the team's
    // createdAt is written at the owning session's boot, so match within this window.
    private const long SelfTeamBootWindowMs = 60_000;

    private static readonly (string Prefix, string EntryType)[] TitleLinePrefixes =
    [
        ("{\"type\":\"custom-title\"", "custom-title"),
        ("{\"type\":\"ai-title\"", "ai-title"),
        ("{\"type\":\"agent-name\"", "agent-name"),
    ];

    private readonly ConcurrentDictionary<string, SessionInfo> sessionSnapshots = new(StringComparer.Ordinal);

    private readonly string claudeDir;
    private readonly IMemoryCache cache;
    private readonly JsonSerializerOptions jsonSerializerOptions;
    private readonly SubagentService subagentService;
    private readonly SessionActivityService activityService;
    private readonly WorkflowService? workflowService;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionService"/> class.
    /// </summary>
    /// <param name="claudeDir">Path to the ~/.claude directory.</param>
    /// <param name="cache">Memory cache for session metadata.</param>
    /// <param name="jsonSerializerOptions">The shared JSON serializer options.</param>
    /// <param name="subagentService">The subagent service for enriching sessions with subagent counts.</param>
    /// <param name="activityService">The activity service for enriching sessions with status and tokens.</param>
    /// <param name="workflowService">Optional service supplying each session's workflow-script counts.</param>
    public SessionService(
        string claudeDir,
        IMemoryCache cache,
        JsonSerializerOptions jsonSerializerOptions,
        SubagentService subagentService,
        SessionActivityService activityService,
        WorkflowService? workflowService = null)
    {
        this.claudeDir = claudeDir;
        this.cache = cache;
        this.jsonSerializerOptions = jsonSerializerOptions;
        this.subagentService = subagentService;
        this.activityService = activityService;
        this.workflowService = workflowService;
    }

    /// <summary>
    /// Clears all in-memory session snapshots. Called on UI refresh so completed
    /// sessions don't persist across page reloads.
    /// </summary>
    public void ClearSnapshots()
        => sessionSnapshots.Clear();

    /// <summary>
    /// Returns sessions ordered by last modification time, up to <paramref name="limit"/>.
    /// </summary>
    /// <param name="limit">The maximum number of sessions to return.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>A read-only list of sessions ordered by last modification time.</returns>
    public async Task<IReadOnlyList<SessionInfo>> GetSessionsAsync(
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = $"sessions:{limit}";
        if (cache.TryGetValue(cacheKey, out IReadOnlyList<SessionInfo>? cached) && cached is not null)
        {
            return cached;
        }

        var sessions = await DiscoverSessionsAsync(cancellationToken);

#pragma warning disable AsyncFixer02 // In-memory LINQ on an already-awaited list
        var result = sessions
            .OrderByDescending(s => s.ModifiedAt)
            .Take(limit)
            .ToList();
#pragma warning restore AsyncFixer02

        cache.Set(cacheKey, (IReadOnlyList<SessionInfo>)result, TimeSpan.FromSeconds(10));
        return result;
    }

    /// <summary>
    /// Returns distinct project paths with their most recent modification times.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>A read-only list of distinct projects with their most recent modification times.</returns>
    public async Task<IReadOnlyList<ProjectInfo>> GetProjectsAsync(
        CancellationToken cancellationToken = default)
    {
        const string cacheKey = "projects";
        if (cache.TryGetValue(cacheKey, out IReadOnlyList<ProjectInfo>? cached) && cached is not null)
        {
            return cached;
        }

        var projectPaths = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        var sessions = await DiscoverSessionsAsync(cancellationToken);

        foreach (var session in sessions)
        {
            if (string.IsNullOrEmpty(session.Project))
            {
                continue;
            }

            if (!projectPaths.TryGetValue(session.Project, out var existing) || session.ModifiedAt > existing)
            {
                projectPaths[session.Project] = session.ModifiedAt;
            }
        }

#pragma warning disable AsyncFixer02 // In-memory LINQ on an already-awaited list
        var projects = projectPaths
            .Select(entry => new ProjectInfo { Path = entry.Key, ModifiedAt = entry.Value })
            .OrderByDescending(p => p.ModifiedAt)
            .ToList();
#pragma warning restore AsyncFixer02

        cache.Set(cacheKey, (IReadOnlyList<ProjectInfo>)projects, TimeSpan.FromSeconds(10));
        return projects;
    }

    private async Task<List<SessionInfo>> DiscoverSessionsAsync(
        CancellationToken cancellationToken)
    {
        var sessionIndexes = await LoadSessionIndexesAsync(cancellationToken);
        var sessions = new List<SessionInfo>();
        var discoveredIds = new HashSet<string>(StringComparer.Ordinal);

        // Discover sessions from tasks/ (primary source)
        var tasksDir = Path.Combine(claudeDir, "tasks");
        if (Directory.Exists(tasksDir))
        {
            foreach (var dir in Directory.GetDirectories(tasksDir))
            {
                var session = await BuildSessionInfoAsync(dir, sessionIndexes, cancellationToken);
                if (session is not null)
                {
                    sessions.Add(session);
                    discoveredIds.Add(session.Id);
                }
            }
        }

        // Discover sessions that have subagents but no tasks
        var preEnrichCount = sessions.Count;
        DiscoverSubagentOnlySessions(sessions, sessionIndexes, discoveredIds);

        // Discover sessions that only exist as JSONL files (e.g. after /clear)
        DiscoverJsonlOnlySessions(sessions, sessionIndexes, discoveredIds);

        // Enrich non-task sessions with activity status and token usage
        // (task-based sessions are already enriched inside BuildSessionInfoAsync)
        for (var i = preEnrichCount; i < sessions.Count; i++)
        {
            sessions[i].ActivityStatus = await activityService.GetActivityStatusAsync(sessions[i].Id, cancellationToken);
            sessions[i].TokenUsage = await activityService.GetTokenUsageAsync(sessions[i].Id, cancellationToken);
        }

        ApplyWorkflowSummaries(sessions);

        // Merge lead sessions into their team sessions so subagents and metadata
        // appear on the team row instead of a separate subagent-only row
        await MergeLeadSessionsAsync(sessions, cancellationToken);

        // Collapse per-session self-team task dirs (tasks/session-<id>/) into the
        // owning session so a session doesn't appear twice (real card + task-holding
        // session-<id> card) and its tasks land on the named card.
        await MergeSelfTeamCardsAsync(sessions, cancellationToken);

        // Snapshot active sessions and restore progress for sessions whose
        // task files were removed (either files only or entire directory).
        ApplyAndMergeSnapshots(sessions, discoveredIds);

        // Runs after the snapshot step so a list whose tasks were just removed still shows
        // the completed progress restored from its snapshot.
        RemoveEmptyOrphanTaskLists(sessions);

        ApplyTranscriptRecency(sessions);

        await ApplyRunningStateAsync(sessions, cancellationToken);

        return sessions;
    }

    /// <summary>
    /// Flags the sessions a Claude Code process is still running. A session matches by its own
    /// id or, for a team card (keyed by team name), by its team's lead session id. A registry
    /// entry whose process has exited is ignored, so a crash that leaves its file behind does
    /// not keep the session running forever. A session matched by its own id also takes the
    /// registry's busy/idle status into its activity status.
    /// </summary>
    private async Task ApplyRunningStateAsync(
        List<SessionInfo> sessions,
        CancellationToken cancellationToken)
    {
        var liveSessions = await LoadLiveSessionsAsync(cancellationToken);
        var registryStatuses = new Dictionary<string, string?>(StringComparer.Ordinal);

#pragma warning disable AsyncFixer02 // In-memory LINQ on an already-awaited list
        foreach (var live in liveSessions.Where(live => live.SessionId is not null && IsProcessAlive(live.Pid)))
        {
            // Only an entry whose process was actually checked may speak for the session's
            // activity: one without a pid is trusted as running, but a stale "busy" left by a
            // crash would otherwise pin the session to thinking.
            registryStatuses[live.SessionId!] = live.Pid is > 0 ? live.Status : null;
        }
#pragma warning restore AsyncFixer02

        if (registryStatuses.Count == 0)
        {
            return;
        }

        foreach (var session in sessions)
        {
            if (registryStatuses.TryGetValue(session.Id, out var registryStatus))
            {
                session.IsRunning = true;
                session.ActivityStatus = SessionActivityService.ApplyRegistryStatus(
                    session.ActivityStatus ?? "idle",
                    registryStatus);
                continue;
            }

            if (!session.IsTeam && !session.Id.StartsWith("session-", StringComparison.Ordinal))
            {
                continue;
            }

            var teamConfig = await TryLoadTeamConfigAsync(session.Id, cancellationToken);
            session.IsRunning = teamConfig?.LeadSessionId is { } leadId && registryStatuses.ContainsKey(leadId);
        }
    }

    /// <summary>
    /// Returns whether the process with the given id is still running. An entry without a pid
    /// is trusted, since the registry file alone is the only evidence available.
    /// </summary>
    private static bool IsProcessAlive(int? pid)
    {
        if (pid is not { } processId || processId <= 0)
        {
            return true;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            // No process with that id
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            // Exists but cannot be inspected (access denied) - it is running
            return true;
        }
    }

    /// <summary>
    /// Copies metadata a team row is missing from its lead session. Uses IsNullOrEmpty so empty
    /// strings from deserialization are treated as missing too.
    /// </summary>
    /// <param name="session">The team session to fill in.</param>
    /// <param name="lead">The lead session to copy from.</param>
    private static void InheritLeadMetadata(
        SessionInfo session,
        SessionInfo lead)
    {
        if (string.IsNullOrEmpty(session.Project))
        {
            session.Project = lead.Project;
        }

        if (string.IsNullOrEmpty(session.Cwd))
        {
            session.Cwd = lead.Cwd;
        }

        if (string.IsNullOrEmpty(session.GitBranch))
        {
            session.GitBranch = lead.GitBranch;
        }

        if (string.IsNullOrEmpty(session.Description))
        {
            session.Description = lead.Description;
        }
    }

    /// <summary>
    /// Flags which sessions have Workflow-tool scripts, using a single index lookup per session.
    /// </summary>
    private void ApplyWorkflowSummaries(List<SessionInfo> sessions)
    {
        if (workflowService is null)
        {
            return;
        }

        foreach (var session in sessions)
        {
            var (hasWorkflow, workflowCount) = workflowService.GetWorkflowSummary(session.Id);
            session.HasWorkflow = hasWorkflow;
            session.WorkflowCount = workflowCount;
        }
    }

    /// <summary>
    /// Advances each session's <see cref="SessionInfo.ModifiedAt"/> to its transcript's
    /// last-write time when that is newer. Task files and subagent directories stop changing
    /// while a conversation keeps going, so without this a long-running session keeps the
    /// timestamp of whatever last touched its directory and sorts as though abandoned.
    /// Never moves a timestamp backwards, so a resumed or restored transcript cannot make a
    /// freshly updated task list look stale.
    /// </summary>
    private void ApplyTranscriptRecency(List<SessionInfo> sessions)
    {
        foreach (var session in sessions)
        {
            var transcriptWriteUtc = activityService.TryGetTranscriptLastWriteUtc(session.Id);
            if (transcriptWriteUtc.HasValue && transcriptWriteUtc.Value > session.ModifiedAt)
            {
                session.ModifiedAt = transcriptWriteUtc.Value;
            }
        }
    }

    /// <summary>
    /// Snapshots sessions that have tasks, restores progress from snapshots
    /// for sessions whose task files were removed but whose directory still
    /// exists, and merges in snapshots for sessions whose entire task directory
    /// has been deleted.
    /// </summary>
    private void ApplyAndMergeSnapshots(
        List<SessionInfo> sessions,
        HashSet<string> discoveredIds)
    {
        foreach (var session in sessions)
        {
            if (session.TaskCount > 0)
            {
                sessionSnapshots[session.Id] = session;
            }
            else if (sessionSnapshots.TryGetValue(session.Id, out var snapshot) && snapshot.TaskCount > 0)
            {
                // Directory exists but all task files removed — restore progress from snapshot
                RestoreCompletedProgress(session, snapshot);
            }
        }

        // Merge in snapshots for sessions whose task dirs have been deleted entirely
        foreach (var (id, snapshot) in sessionSnapshots)
        {
            if (!discoveredIds.Contains(id))
            {
                RestoreCompletedProgress(snapshot, snapshot);
                sessions.Add(snapshot);
            }
        }
    }

    /// <summary>
    /// Removes cards for session-{prefix} task lists that hold nothing and belong to nobody: no
    /// task files, no team config, and no owner (the self-team merge already folded every list
    /// whose owner resolves). Claude Code leaves such a directory behind whenever a list is
    /// emptied, typically the list a resumed session wrote to under an id with no transcript,
    /// and keeps only its .lock and .highwatermark files, so the card would show an empty board.
    /// Only Claude Code's own list naming (session- plus 8 hex digits) qualifies.
    /// </summary>
    private void RemoveEmptyOrphanTaskLists(List<SessionInfo> sessions)
        => sessions.RemoveAll(session =>
            IsSelfTeamListName(session.Id) &&
            session is { TaskCount: 0, IsTeam: false, SubagentCount: 0 } &&
            !File.Exists(Path.Combine(claudeDir, "teams", session.Id, "config.json")) &&
            IsTaskDirEmpty(Path.Combine(claudeDir, "tasks", session.Id)));

    private static bool IsSelfTeamListName(string id)
        => id.Length == "session-".Length + 8 &&
           id.StartsWith("session-", StringComparison.Ordinal) &&
           !id.AsSpan("session-".Length).ContainsAnyExcept("0123456789abcdef");

    private static bool IsTaskDirEmpty(string taskDir)
    {
        try
        {
            return !Directory.Exists(taskDir) || Directory.GetFiles(taskDir, "*.json").Length == 0;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void RestoreCompletedProgress(
        SessionInfo target,
        SessionInfo source)
    {
        target.IsCompleted = true;
        target.Progress = 100;
        target.TaskCount = source.TaskCount;
        target.Completed = source.TaskCount;
        target.Pending = 0;
        target.InProgress = 0;
        target.PeakTaskCount = source.PeakTaskCount > 0
            ? source.PeakTaskCount
            : source.TaskCount;
    }

    private void DiscoverSubagentOnlySessions(
        List<SessionInfo> sessions,
        Dictionary<string, SessionIndex> sessionIndexes,
        HashSet<string> discoveredIds)
    {
        var projectsDir = Path.Combine(claudeDir, "projects");
        if (!Directory.Exists(projectsDir))
        {
            return;
        }

        foreach (var hashDir in Directory.GetDirectories(projectsDir))
        {
            foreach (var sessionDir in Directory.GetDirectories(hashDir))
            {
                var sessionId = Path.GetFileName(sessionDir);
                if (discoveredIds.Contains(sessionId))
                {
                    continue;
                }

                var (subagentTotal, subagentActive) = subagentService.GetSubagentCounts(sessionId);
                if (subagentTotal == 0)
                {
                    continue;
                }

                var index = sessionIndexes.GetValueOrDefault(sessionId);
                sessions.Add(new SessionInfo
                {
                    Id = sessionId,
                    Name = index?.CustomTitle
                           ?? index?.Description
                           ?? ProjectDisplayName(index?.ProjectPath)
                           ?? ProjectDisplayName(index?.Cwd)
                           ?? sessionId,
                    Project = index?.ProjectPath ?? index?.Cwd,
                    Cwd = index?.Cwd,
                    Description = index?.Description,
                    GitBranch = index?.GitBranch,
                    HasPlan = PlanExistsForSession(index?.Slug ?? sessionId),
                    ModifiedAt = GetDirectoryLastWriteUtc(sessionDir),
                    CreatedAt = index?.CreatedAt,
                    Slug = index?.Slug ?? sessionId,
                    Goal = index?.Goal,
                    SubagentCount = subagentTotal,
                    ActiveSubagentCount = subagentActive,
                });
                discoveredIds.Add(sessionId);
            }
        }
    }

    /// <summary>
    /// Merges lead (parent) sessions into their team sessions so that subagent counts,
    /// project paths, and git branches appear on the team row in the sidebar.
    /// Lead sessions that have no tasks of their own are removed from the list.
    /// </summary>
    /// <summary>
    /// Discovers sessions that exist only as JSONL transcript files (e.g. created by /clear)
    /// with no corresponding task directory or subagent directory.
    /// </summary>
    private void DiscoverJsonlOnlySessions(
        List<SessionInfo> sessions,
        Dictionary<string, SessionIndex> sessionIndexes,
        HashSet<string> discoveredIds)
    {
        var projectsDir = Path.Combine(claudeDir, "projects");
        if (!Directory.Exists(projectsDir))
        {
            return;
        }

        foreach (var hashDir in Directory.GetDirectories(projectsDir))
        {
            foreach (var jsonlFile in Directory.GetFiles(hashDir, "*.jsonl"))
            {
                var sessionId = Path.GetFileNameWithoutExtension(jsonlFile);
                if (discoveredIds.Contains(sessionId))
                {
                    continue;
                }

                DateTime lastWriteUtc;

                try
                {
                    lastWriteUtc = File.GetLastWriteTimeUtc(jsonlFile);
                }
                catch (IOException)
                {
                    continue;
                }

                var index = sessionIndexes.GetValueOrDefault(sessionId);

                sessions.Add(new SessionInfo
                {
                    Id = sessionId,
                    Name = index?.CustomTitle
                           ?? index?.Description
                           ?? ProjectDisplayName(index?.ProjectPath)
                           ?? ProjectDisplayName(index?.Cwd)
                           ?? sessionId,
                    Project = index?.ProjectPath ?? index?.Cwd,
                    Cwd = index?.Cwd,
                    Description = index?.Description,
                    GitBranch = index?.GitBranch,
                    HasPlan = PlanExistsForSession(index?.Slug ?? sessionId),
                    ModifiedAt = lastWriteUtc,
                    CreatedAt = index?.CreatedAt,
                    Slug = index?.Slug ?? sessionId,
                    Goal = index?.Goal,
                });

                discoveredIds.Add(sessionId);
            }
        }
    }

    private async Task MergeLeadSessionsAsync(
        List<SessionInfo> sessions,
        CancellationToken cancellationToken)
    {
        var leadIdsToRemove = new HashSet<string>(StringComparer.Ordinal);

        foreach (var session in sessions)
        {
            if (!session.IsTeam)
            {
                continue;
            }

            var teamConfig = await TryLoadTeamConfigAsync(session.Id, cancellationToken);
            if (teamConfig?.LeadSessionId is null)
            {
                continue;
            }

            var lead = sessions.Find(s => s.Id == teamConfig.LeadSessionId);
            if (lead is null)
            {
                continue;
            }

            // Transfer subagent counts from lead to team session
            session.SubagentCount += lead.SubagentCount;
            session.ActiveSubagentCount += lead.ActiveSubagentCount;

            // A team row is keyed by team name, so it has no transcript of its own and
            // ApplyTranscriptRecency cannot reach it. The conversation driving the team is the
            // lead's, and the task-less lead row is about to be removed along with its
            // timestamp, so take the lead's transcript time here.
            var leadTranscriptUtc = activityService.TryGetTranscriptLastWriteUtc(teamConfig.LeadSessionId);
            if (leadTranscriptUtc.HasValue && leadTranscriptUtc.Value > session.ModifiedAt)
            {
                session.ModifiedAt = leadTranscriptUtc.Value;
            }

            InheritLeadMetadata(session, lead);

            // Remove the lead session if it has no tasks (subagent-only entry)
            if (lead.TaskCount == 0)
            {
                leadIdsToRemove.Add(lead.Id);
            }
        }

        if (leadIdsToRemove.Count > 0)
        {
            sessions.RemoveAll(s => leadIdsToRemove.Contains(s.Id));
        }
    }

    private static DateTime GetDirectoryLastWriteUtc(string directory)
    {
        try
        {
            return Directory.GetLastWriteTimeUtc(directory);
        }
        catch (IOException)
        {
            return DateTime.UtcNow;
        }
    }

    private async Task<SessionInfo?> BuildSessionInfoAsync(
        string sessionDir,
        Dictionary<string, SessionIndex> sessionIndexes,
        CancellationToken cancellationToken)
    {
        var sessionId = Path.GetFileName(sessionDir);
        var taskFiles = Directory.GetFiles(sessionDir, "*.json");

        var index = sessionIndexes.GetValueOrDefault(sessionId);
        var teamConfig = await TryLoadTeamConfigAsync(sessionId, cancellationToken);

        // For team sessions, look up the lead session's metadata
        SessionIndex? leadIndex = null;

        if (teamConfig?.LeadSessionId is not null)
        {
            sessionIndexes.TryGetValue(teamConfig.LeadSessionId, out leadIndex);
        }

        SessionInfo session;

        if (taskFiles.Length == 0)
        {
            var slug = index?.Slug ?? leadIndex?.Slug ?? sessionId;
            session = new SessionInfo
            {
                Id = sessionId,
                Name = ResolveSessionName(sessionId, index, teamConfig),
                Project = index?.ProjectPath ?? index?.Cwd
                          ?? leadIndex?.ProjectPath ?? leadIndex?.Cwd
                          ?? teamConfig?.WorkingDir,
                Cwd = index?.Cwd ?? leadIndex?.Cwd,
                Description = index?.Description ?? leadIndex?.Description,
                GitBranch = index?.GitBranch ?? leadIndex?.GitBranch,
                HasPlan = PlanExistsForSession(slug),
                IsTeam = teamConfig is not null && !IsAutoSelfTeam(teamConfig),
                MemberCount = IsAutoSelfTeam(teamConfig) ? 0 : teamConfig?.Members?.Count ?? 0,
                ModifiedAt = GetDirectoryLastWriteUtc(sessionDir),
                CreatedAt = index?.CreatedAt,
                Slug = slug,
                Goal = index?.Goal ?? leadIndex?.Goal,
            };
        }
        else
        {
            session = await BuildActiveSessionAsync(
                sessionId,
                taskFiles,
                index,
                leadIndex,
                teamConfig,
                cancellationToken);
        }

        // Enrich with subagent counts
        var (subagentTotal, subagentActive) = subagentService.GetSubagentCounts(sessionId);
        session.SubagentCount = subagentTotal;
        session.ActiveSubagentCount = subagentActive;

        // Enrich with activity status and token usage
        session.ActivityStatus = await activityService.GetActivityStatusAsync(sessionId, cancellationToken);
        session.TokenUsage = await activityService.GetTokenUsageAsync(sessionId, cancellationToken);

        return session;
    }

    private async Task<SessionInfo> BuildActiveSessionAsync(
        string sessionId,
        string[] taskFiles,
        SessionIndex? index,
        SessionIndex? leadIndex,
        TeamConfig? teamConfig,
        CancellationToken cancellationToken)
    {
        var (tasks, latestModified) = await ReadTaskFilesAsync(taskFiles, cancellationToken);

        var project = index?.ProjectPath
                      ?? index?.Cwd
                      ?? leadIndex?.ProjectPath
                      ?? leadIndex?.Cwd
                      ?? teamConfig?.WorkingDir;

        var slug = index?.Slug ?? leadIndex?.Slug ?? sessionId;

        var session = new SessionInfo
        {
            Id = sessionId,
            Name = ResolveSessionName(sessionId, index, teamConfig),
            Project = project,
            Cwd = index?.Cwd ?? leadIndex?.Cwd,
            Description = index?.Description ?? leadIndex?.Description,
            GitBranch = index?.GitBranch ?? leadIndex?.GitBranch,
            TaskCount = tasks.Count,
            Pending = tasks.Count(t => t.Status == "pending"),
            InProgress = tasks.Count(t => t.Status == "in_progress"),
            Completed = tasks.Count(t => t.Status == "completed"),
            HasPlan = PlanExistsForSession(slug),
            IsTeam = teamConfig is not null && !IsAutoSelfTeam(teamConfig),
            MemberCount = IsAutoSelfTeam(teamConfig) ? 0 : teamConfig?.Members?.Count ?? 0,
            ModifiedAt = latestModified == DateTime.MinValue ? DateTime.UtcNow : latestModified,
            CreatedAt = index?.CreatedAt,
            Slug = slug,
            Goal = index?.Goal ?? leadIndex?.Goal,
        };

        session.Progress = session.TaskCount > 0
            ? (int)System.Math.Round(100.0 * session.Completed / session.TaskCount)
            : 0;

        return session;
    }

    private static string ResolveSessionName(
        string sessionId,
        SessionIndex? index,
        TeamConfig? teamConfig)
        => teamConfig?.Name ??
           index?.CustomTitle ??
           index?.Description ??
           ProjectDisplayName(index?.ProjectPath) ??
           ProjectDisplayName(index?.Cwd) ??
           sessionId;

    /// <summary>
    /// Determines whether a loaded team config is an auto-created single-member "self-team"
    /// rather than a real multi-agent team. Recent Claude Code releases write a
    /// teams/session-{id}/config.json (sole member = the team-lead) for every session; treating
    /// these as teams makes every solo session render a phantom team badge and member panel.
    /// Such a config is treated as a plain session until a real teammate joins (members &gt; 1).
    /// </summary>
    /// <param name="teamConfig">The loaded team configuration, or null.</param>
    /// <returns><c>true</c> when the config is an auto-created self-team; otherwise <c>false</c>.</returns>
    private static bool IsAutoSelfTeam(TeamConfig? teamConfig)
    {
        if (teamConfig?.Members is null)
        {
            return false;
        }

        var namedSession = IsSessionNamedTeam(teamConfig);
        var soleLead = teamConfig.Members.Count == 0
                       || (teamConfig.Members.Count == 1
                           && string.Equals(teamConfig.Members[0]?.AgentType, "team-lead", StringComparison.Ordinal));
        return namedSession && soleLead;
    }

    /// <summary>
    /// Determines whether a team config is one Claude Code created for a session itself
    /// (named session-{id prefix}) rather than a team the user named. Unlike
    /// <see cref="IsAutoSelfTeam"/> this stays true after teammates join, because joining does
    /// not change which session owns the list.
    /// </summary>
    /// <param name="teamConfig">The loaded team configuration, or null.</param>
    /// <returns><c>true</c> when the team is named after a session; otherwise <c>false</c>.</returns>
    private static bool IsSessionNamedTeam(
        [NotNullWhen(true)] TeamConfig? teamConfig)
        => teamConfig?.Name is { } name
           && name.StartsWith("session-", StringComparison.Ordinal);

    /// <summary>
    /// Determines whether a team's leadSessionId names no session with a transcript — the id a
    /// resumed session was given for its list while it keeps writing its original transcript.
    /// </summary>
    /// <param name="teamConfig">The loaded team configuration.</param>
    /// <returns><c>true</c> when the lead id has no transcript; otherwise <c>false</c>.</returns>
    private bool HasGhostLead(TeamConfig teamConfig)
        => teamConfig.LeadSessionId is not { } leadId
           || activityService.TryGetTranscriptLastWriteUtc(leadId) is null;

    private async Task<(List<ClaudeTask> Tasks, DateTime LatestModified)> ReadTaskFilesAsync(
        string[] taskFiles,
        CancellationToken cancellationToken)
    {
        var tasks = new List<ClaudeTask>();
        var latestModified = DateTime.MinValue;

        foreach (var file in taskFiles)
        {
            try
            {
                // Read modification time BEFORE content (TOCTOU fix: conservative direction)
                var fileModified = File.GetLastWriteTimeUtc(file);

                var json = await File.ReadAllTextAsync(file, cancellationToken);
                var task = JsonSerializer.Deserialize<ClaudeTask>(json, jsonSerializerOptions);
                if (task is not null && !task.IsInternal)
                {
                    tasks.Add(task);
                }

                if (fileModified > latestModified)
                {
                    latestModified = fileModified;
                }
            }
            catch (JsonException)
            {
                // Skip malformed task files
            }
            catch (IOException)
            {
                // Skip locked files
            }
        }

        return (tasks, latestModified);
    }

    private async Task<Dictionary<string, SessionIndex>> LoadSessionIndexesAsync(
        CancellationToken cancellationToken)
    {
        var indexes = new Dictionary<string, SessionIndex>(StringComparer.Ordinal);
        var projectsDir = Path.Combine(claudeDir, "projects");

        if (!Directory.Exists(projectsDir))
        {
            return indexes;
        }

        foreach (var hashDir in Directory.GetDirectories(projectsDir))
        {
            var originalPath = await ReadOriginalPathAsync(hashDir, cancellationToken);

            await LoadIndexEntriesAsync(hashDir, indexes, cancellationToken);
            await DiscoverJsonlSessionsAsync(hashDir, originalPath, indexes, cancellationToken);
        }

        return indexes;
    }

    private async Task LoadIndexEntriesAsync(
        string hashDir,
        Dictionary<string, SessionIndex> indexes,
        CancellationToken cancellationToken)
    {
        var indexFile = Path.Combine(hashDir, "sessions-index.json");
        if (!File.Exists(indexFile))
        {
            return;
        }

        try
        {
            var json = await File.ReadAllTextAsync(indexFile, cancellationToken);
            var parsed = JsonSerializer.Deserialize<SessionIndexFile>(json, jsonSerializerOptions);
            if (parsed?.Entries is null)
            {
                return;
            }

            foreach (var entry in parsed.Entries.Where(entry => entry.Id is not null))
            {
                indexes[entry.Id!] = entry;
            }
        }
        catch (JsonException)
        {
            // Skip malformed index files
        }
        catch (IOException)
        {
            // Skip locked files
        }
    }

    private static async Task DiscoverJsonlSessionsAsync(
        string hashDir,
        string? projectPath,
        Dictionary<string, SessionIndex> indexes,
        CancellationToken cancellationToken)
    {
        foreach (var jsonlFile in Directory.GetFiles(hashDir, "*.jsonl"))
        {
            var fileSessionId = Path.GetFileNameWithoutExtension(jsonlFile);
            var metadata = await TryReadJsonlMetadataAsync(jsonlFile, cancellationToken);
            PropagateSlugToParent(metadata, indexes);
            MergeOrInsertIndexEntry(fileSessionId, projectPath, metadata, indexes);
        }
    }

    /// <summary>
    /// Child JSONL files reference the parent sessionId and carry the slug. Propagate
    /// the slug to the parent session's index entry when missing.
    /// </summary>
    private static void PropagateSlugToParent(
        JsonlMetadata metadata,
        Dictionary<string, SessionIndex> indexes)
    {
        if (metadata.ParentSessionId is null ||
            metadata.Slug is null ||
            !indexes.TryGetValue(metadata.ParentSessionId, out var parentIndex) ||
            parentIndex.Slug is not null)
        {
            return;
        }

        parentIndex.Slug = metadata.Slug;
    }

    /// <summary>
    /// Merges metadata into an existing index entry, or inserts a new one when not present.
    /// "Shadow" JSONLs (those without any cwd records, e.g. files that only carry a
    /// custom-title or agent-name when a session is continued from a worktree) can only
    /// fill in scalars they uniquely carry — they must not overwrite a previously
    /// resolved entry's project or cwd.
    /// </summary>
    private static void MergeOrInsertIndexEntry(
        string fileSessionId,
        string? projectPath,
        JsonlMetadata metadata,
        Dictionary<string, SessionIndex> indexes)
    {
        var candidateProject = projectPath ?? metadata.Cwd;
        var isShadow = metadata.Cwd is null;

        if (!indexes.TryGetValue(fileSessionId, out var existing))
        {
            indexes[fileSessionId] = new SessionIndex
            {
                Id = fileSessionId,
                ProjectPath = candidateProject,
                Cwd = metadata.LatestCwd,
                GitBranch = metadata.GitBranch,
                Slug = metadata.Slug,
                CustomTitle = metadata.CustomTitle,
                Goal = metadata.Goal,
            };
            return;
        }

        existing.Slug ??= metadata.Slug;
        existing.CustomTitle ??= metadata.CustomTitle;

        if (isShadow)
        {
            // Shadow contributes scalars only — preserve any previously resolved project/cwd/branch.
            existing.ProjectPath ??= candidateProject;
            existing.GitBranch ??= metadata.GitBranch;
            return;
        }

        // Strong entry — let its project/cwd/branch take precedence over earlier siblings
        // and over sessions-index.json, which records the branch a session started on.
        existing.ProjectPath = candidateProject ?? existing.ProjectPath;
        existing.Cwd = metadata.LatestCwd ?? existing.Cwd;
        existing.GitBranch = metadata.GitBranch ?? existing.GitBranch;

        // Goal is direct-assigned (not guarded) so a met/cleared goal propagates as
        // null rather than sticking to a stale value from an earlier scan.
        existing.Goal = metadata.Goal;
    }

    /// <summary>
    /// Scans a session JSONL file to extract metadata. The head scan reads up to
    /// 250 lines to find slug, parent session, and custom title. A tail scan then
    /// captures the most recent cwd and git branch, so a session that changes directory
    /// or switches branch mid-run shows where it is now rather than where it started.
    /// </summary>
    private static async Task<JsonlMetadata> TryReadJsonlMetadataAsync(
        string jsonlFile,
        CancellationToken cancellationToken)
    {
        string? firstCwd = null;
        string? latestCwd = null;
        string? gitBranch = null;
        string? goal = null;
        string? slug = null;
        string? parentSessionId = null;
        string? customTitle = null;
        string? aiTitle = null;
        string? agentName = null;
        long fileLength = 0;

        try
        {
            fileLength = new FileInfo(jsonlFile).Length;

            using var reader = new StreamReader(jsonlFile);

            for (var i = 0; i < 250; i++)
            {
                var line = await reader.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    break;
                }

                // Blank and partial lines are skipped by ExtractJsonlFields' '{' guard.
                ExtractJsonlFields(line, ref firstCwd, ref latestCwd, ref gitBranch, ref goal, ref slug, ref parentSessionId, ref customTitle, ref aiTitle, ref agentName);
            }
        }
        catch (IOException)
        {
            // Skip on error — metadata is best-effort
        }

        // A /goal is often set deep in a session (past the 250-line head window), so the tail
        // value supersedes the head; latestCwd, gitBranch and the titles likewise track a late change.
        var tail = fileLength > MetadataTailReadSize
            ? await TryReadTailMetadataAsync(jsonlFile, cancellationToken)
            : new TailMetadata();

        return new JsonlMetadata
        {
            Cwd = firstCwd,
            LatestCwd = tail.Cwd ?? latestCwd ?? firstCwd,
            GitBranch = tail.GitBranch ?? gitBranch,
            Slug = slug,
            ParentSessionId = parentSessionId,
            CustomTitle = tail.CustomTitle ?? customTitle ?? tail.AiTitle ?? aiTitle ?? tail.AgentName ?? agentName,
            Goal = tail.SawGoal ? tail.Goal : goal,
        };
    }

    /// <summary>
    /// Reads the tail of a session JSONL file and returns the most recent cwd, git branch,
    /// titles and /goal event found. <c>SawGoal</c> is true when any goal event (set, met, or
    /// clear) appears in the tail, in which case <c>Goal</c> is the value to apply (null for a
    /// met/cleared goal); false means the tail carries no goal event and the head value should
    /// be kept.
    /// </summary>
    private static async Task<TailMetadata> TryReadTailMetadataAsync(
        string jsonlFile,
        CancellationToken cancellationToken)
    {
        try
        {
            // The window widens until it holds a line carrying a cwd: large bookkeeping lines
            // at the end of a transcript would otherwise hide the latest cwd and branch. It also
            // widens until it holds a title, up to TitleTailReadSize: Claude Code re-appends its
            // title lines so they stay that close to the end, and a transcript with no title
            // must not be read all the way to the 1MB cap on every poll.
            var tailMetadata = await TranscriptTailReader.ScanAsync(
                jsonlFile,
                MetadataTailReadSize,
                ScanTailMetadata,
                metadata => metadata.Cwd is not null && (metadata.HasTitle || metadata.CoversTitleWindow),
                cancellationToken);

            return tailMetadata ?? new TailMetadata();
        }
        catch (IOException)
        {
            // Skip on error — tail scan is best-effort
            return new TailMetadata();
        }
    }

    /// <summary>
    /// Scans a transcript tail newest-first for the most recent cwd, git branch, titles and
    /// goal event.
    /// </summary>
    private static TailMetadata ScanTailMetadata(string tail)
    {
        var metadata = new TailMetadata
        {
            // A window yields at most one character per byte, so more than half the title
            // window in characters means the window read was at least TitleTailReadSize.
            CoversTitleWindow = tail.Length > TitleTailReadSize / 2,
        };

        // Iterate newest-first so the first value of each kind found is the most recent.
        var lines = tail.Split('\n');
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.Length == 0 || line[0] != '{')
            {
                continue;
            }

            // Title lines are bookkeeping, so they are matched before the bookkeeping skip.
            if (TryApplyTailTitle(line, metadata) || TranscriptTailReader.IsBookkeepingLine(line))
            {
                continue;
            }

            if (ApplyTailLine(line, metadata))
            {
                break;
            }
        }

        return metadata;
    }

    /// <summary>
    /// Fills in the title a newest-first tail line carries, when the line is a
    /// <c>custom-title</c>, <c>ai-title</c> or <c>agent-name</c> entry and that kind is
    /// still missing. Returns true for a title line, so the caller skips it.
    /// </summary>
    private static bool TryApplyTailTitle(
        string line,
        TailMetadata metadata)
    {
        string? kind = null;

        foreach (var (prefix, entryType) in TitleLinePrefixes)
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                kind = entryType;
                break;
            }
        }

        if (kind is null)
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            switch (kind)
            {
                case "custom-title":
                    metadata.CustomTitle ??= ReadTitleValue(root, "customTitle");
                    break;
                case "ai-title":
                    metadata.AiTitle ??= ReadTitleValue(root, "aiTitle");
                    break;
                default:
                    metadata.AgentName ??= ReadTitleValue(root, "agentName");
                    break;
            }
        }
        catch (JsonException)
        {
            // Skip malformed lines
        }

        return true;
    }

    /// <summary>
    /// Fills in whichever of cwd, git branch and goal a newest-first tail line carries and is
    /// still missing. Returns true once those and a title are known, so the scan can stop.
    /// </summary>
    private static bool ApplyTailLine(
        string line,
        TailMetadata metadata)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            if (metadata.Cwd is null && root.TryGetProperty("cwd", out var cwdEl) && !string.IsNullOrEmpty(cwdEl.GetString()))
            {
                metadata.Cwd = cwdEl.GetString();
            }

            if (metadata.GitBranch is null && root.TryGetProperty("gitBranch", out var branchEl) && !string.IsNullOrEmpty(branchEl.GetString()))
            {
                metadata.GitBranch = branchEl.GetString();
            }

            if (!metadata.SawGoal && TryExtractGoalFromLine(root, out var goalValue))
            {
                metadata.Goal = goalValue;
                metadata.SawGoal = true;
            }
        }
        catch (JsonException)
        {
            // Skip malformed lines
        }

        return metadata.Cwd is not null && metadata.GitBranch is not null && metadata.SawGoal && metadata.HasTitle;
    }

    /// <summary>
    /// Extracts known metadata fields from a single JSONL line. <paramref name="firstCwd"/>
    /// captures the first cwd seen; <paramref name="latestCwd"/> is overwritten with every
    /// cwd found so the head scan's last value wins.
    /// </summary>
    private static void ExtractJsonlFields(
        string line,
        ref string? firstCwd,
        ref string? latestCwd,
        ref string? gitBranch,
        ref string? goal,
        ref string? slug,
        ref string? parentSessionId,
        ref string? customTitle,
        ref string? aiTitle,
        ref string? agentName)
    {
        if (line.Length == 0 || line[0] != '{')
        {
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            if (root.TryGetProperty("cwd", out var cwdEl))
            {
                var value = cwdEl.GetString();
                if (!string.IsNullOrEmpty(value))
                {
                    firstCwd ??= value;
                    latestCwd = value;
                }
            }

            // Last-write-wins: a session can switch branch, and the latest one is where it is now.
            if (root.TryGetProperty("gitBranch", out var branchEl) && !string.IsNullOrEmpty(branchEl.GetString()))
            {
                gitBranch = branchEl.GetString();
            }

            // Forward scan, last-write-wins: a later goal event supersedes an earlier one.
            if (TryExtractGoalFromLine(root, out var goalValue))
            {
                goal = goalValue;
            }

            if (slug is null && root.TryGetProperty("slug", out var slugEl))
            {
                slug = slugEl.GetString();
            }

            if (parentSessionId is null && root.TryGetProperty("sessionId", out var sidEl))
            {
                parentSessionId = sidEl.GetString();
            }

            if (root.TryGetProperty("type", out var typeEl))
            {
                ExtractTitleField(root, typeEl.GetString(), ref customTitle, ref aiTitle, ref agentName);
            }
        }
        catch (JsonException)
        {
            // Skip malformed lines
        }
    }

    /// <summary>
    /// Detects a session /goal event on a JSONL line. A goal_status attachment carries
    /// the active condition (an unmet goal); a met goal auto-clears in Claude Code and
    /// is treated as removal, the same as a <c>/goal clear</c> command line. Returns
    /// true when the line is a goal event, with <paramref name="goal"/> set to the
    /// condition to apply (null for a met/cleared goal); false leaves the caller's
    /// current value unchanged.
    /// </summary>
    private static bool TryExtractGoalFromLine(
        JsonElement root,
        out string? goal)
    {
        goal = null;

        if (root.TryGetProperty("type", out var typeEl))
        {
            var type = typeEl.GetString();

            if (string.Equals(type, "attachment", StringComparison.Ordinal) &&
                root.TryGetProperty("attachment", out var attachmentEl) &&
                attachmentEl.TryGetProperty("type", out var attachmentTypeEl) &&
                string.Equals(attachmentTypeEl.GetString(), "goal_status", StringComparison.Ordinal))
            {
                var met = attachmentEl.TryGetProperty("met", out var metEl) &&
                          metEl.ValueKind == JsonValueKind.True;
                if (!met && attachmentEl.TryGetProperty("condition", out var conditionEl))
                {
                    goal = conditionEl.GetString();
                }

                return true;
            }

            if (string.Equals(type, "user", StringComparison.Ordinal) &&
                root.TryGetProperty("message", out var messageEl) &&
                messageEl.TryGetProperty("content", out var contentEl) &&
                contentEl.ValueKind == JsonValueKind.String)
            {
                var content = contentEl.GetString();
                if (content is not null &&
                    content.Contains("<command-name>/goal</command-name>", StringComparison.Ordinal) &&
                    IsGoalClearArgs(content))
                {
                    // /goal clear — explicit removal.
                    goal = null;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Returns true when the command arguments of a /goal command line begin with
    /// "clear" (ignoring leading whitespace), i.e. a <c>/goal clear</c> invocation.
    /// Mirrors the upstream <c>&lt;command-args&gt;\s*clear</c> match without a regex.
    /// </summary>
    private static bool IsGoalClearArgs(string content)
    {
        const string openTag = "<command-args>";
        var start = content.IndexOf(openTag, StringComparison.Ordinal);
        if (start < 0)
        {
            return false;
        }

        var args = content.AsSpan(start + openTag.Length).TrimStart();
        return args.StartsWith("clear", StringComparison.Ordinal);
    }

    // Background "claude agents" sessions emit ai-title/agent-name records instead of
    // a user-set custom-title; capture all three so the caller can apply priority
    // custom-title > ai-title > agent-name.
    private static void ExtractTitleField(
        JsonElement root,
        string? entryType,
        ref string? customTitle,
        ref string? aiTitle,
        ref string? agentName)
    {
        // Forward scan, last-write-wins within a kind: a renamed session or a regenerated
        // ai-title shows its current value. A skipped value never erases an earlier one.
        if (entryType == "custom-title")
        {
            customTitle = ReadTitleValue(root, "customTitle") ?? customTitle;
        }
        else if (entryType == "ai-title")
        {
            aiTitle = ReadTitleValue(root, "aiTitle") ?? aiTitle;
        }
        else if (entryType == "agent-name")
        {
            agentName = ReadTitleValue(root, "agentName") ?? agentName;
        }
    }

    private static string? ReadTitleValue(
        JsonElement root,
        string propertyName)
    {
        if (root.TryGetProperty(propertyName, out var valueEl) &&
            valueEl.GetString() is { Length: > 0 } value &&
            value[0] != '<')
        {
            return value;
        }

        return null;
    }

    private async Task<string?> ReadOriginalPathAsync(
        string hashDir,
        CancellationToken cancellationToken)
    {
        var indexFile = Path.Combine(hashDir, "sessions-index.json");
        if (!File.Exists(indexFile))
        {
            return null;
        }

        try
        {
            var json = await File.ReadAllTextAsync(indexFile, cancellationToken);
            var parsed = JsonSerializer.Deserialize<SessionIndexFile>(json, jsonSerializerOptions);
            return parsed?.OriginalPath;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private async Task<TeamConfig?> TryLoadTeamConfigAsync(
        string sessionId,
        CancellationToken cancellationToken)
    {
        var configFile = Path.Combine(claudeDir, "teams", sessionId, "config.json");
        if (!File.Exists(configFile))
        {
            return null;
        }

        try
        {
            var json = await File.ReadAllTextAsync(configFile, cancellationToken);
            return JsonSerializer.Deserialize<TeamConfig>(json, jsonSerializerOptions);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Resolves the task directory a session's tasks actually live in. Claude Code stores
    /// a session's tasks under a per-session self-team list (tasks/session-{id}/), so a live
    /// session's own tasks/{id}/ dir is often empty while the real tasks sit under a team dir
    /// it owns. Returns the owning team task directory (the one with the most tasks when a
    /// session owns several), or null when there is nothing to redirect to. A resumed session
    /// writes to a fresh list under a ghost-led self-team, so a list linked to it through the
    /// live-session registry wins over its original, now stale, prefix-derived list.
    /// </summary>
    /// <param name="sessionId">The session identifier to resolve tasks for.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The absolute path of the owning task directory, or null.</returns>
    public async Task<string?> GetCustomTaskDirAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionId);

        var teamsDir = Path.Combine(claudeDir, "teams");
        if (!Directory.Exists(teamsDir))
        {
            return null;
        }

        var tasksRoot = Path.GetFullPath(Path.Combine(claudeDir, "tasks"));
        var (bestDir, bestCount, bridgedDir) = await FindOwnedTeamTaskDirsAsync(sessionId, teamsDir, tasksRoot, cancellationToken);
        if (bridgedDir is not null)
        {
            return bridgedDir;
        }

        // Prefix-derived self-team dir: Claude Code names a session's own list
        // session-{first-8-hex-of-id}. Covers the config-less case the teams scan misses.
        var (prefixDir, prefixCount) = ResolvePrefixTaskDir(sessionId, tasksRoot);
        if (prefixDir is null)
        {
            return bestDir;
        }

        var prefixIsBest = string.Equals(bestDir, prefixDir, StringComparison.OrdinalIgnoreCase);
        if (!prefixIsBest && prefixCount <= bestCount)
        {
            return bestDir;
        }

        if (await IsPrefixListSupersededAsync(sessionId, prefixDir, cancellationToken))
        {
            return prefixIsBest ? null : bestDir;
        }

        return prefixDir;
    }

    /// <summary>
    /// Determines whether a session's own prefix-derived list has been superseded: its
    /// transcript records a successful TaskCreate issued after the list last changed, so that
    /// task went to another list. A resumed session writes to a fresh list, and once it ends
    /// nothing else on disk links it back, so this is what keeps the original list from
    /// resurfacing as the session's current tasks.
    /// </summary>
    private async Task<bool> IsPrefixListSupersededAsync(
        string sessionId,
        string prefixDir,
        CancellationToken cancellationToken)
    {
        DateTime changedUtc;

        try
        {
            changedUtc = Directory.GetLastWriteTimeUtc(prefixDir);
        }
        catch (IOException)
        {
            return false;
        }

        return await activityService.HasTaskCreateAfterAsync(sessionId, changedUtc, cancellationToken);
    }

    /// <summary>
    /// Scans the team configs for task directories a session owns: by leadSessionId (the one
    /// with the most tasks wins) and, separately, through the live-session registry for a
    /// session-named team whose lead is a ghost (the list a resumed session writes to).
    /// </summary>
    private async Task<(string? BestDir, int BestCount, string? BridgedDir)> FindOwnedTeamTaskDirsAsync(
        string sessionId,
        string teamsDir,
        string tasksRoot,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<LiveSession>? liveSessions = null;
        string? bestDir = null;
        var bestCount = -1;
        string? bridgedDir = null;
        var bridgedCount = -1;

        foreach (var teamDir in Directory.GetDirectories(teamsDir))
        {
            var teamName = Path.GetFileName(teamDir);
            var teamConfig = await TryLoadTeamConfigAsync(teamName, cancellationToken);
            if (teamConfig is null)
            {
                continue;
            }

            var owns = string.Equals(teamConfig.LeadSessionId, sessionId, StringComparison.Ordinal);
            var bridged = false;

            if (!owns && IsSessionNamedTeam(teamConfig) && HasGhostLead(teamConfig))
            {
                liveSessions ??= await LoadLiveSessionsAsync(cancellationToken);
                bridged = string.Equals(ResolveSelfTeamOwnerId(teamConfig, liveSessions), sessionId, StringComparison.Ordinal);
            }

            if (!owns && !bridged)
            {
                continue;
            }

            var teamTaskDir = Path.GetFullPath(Path.Combine(tasksRoot, teamName));
            if (!PathHelper.IsUnderDirectory(teamTaskDir, tasksRoot) || !Directory.Exists(teamTaskDir))
            {
                continue;
            }

            var count = Directory.GetFiles(teamTaskDir, "*.json").Length;
            if (bridged && count > bridgedCount)
            {
                bridgedCount = count;
                bridgedDir = teamTaskDir;
            }
            else if (!bridged && count > bestCount)
            {
                bestCount = count;
                bestDir = teamTaskDir;
            }
        }

        return (bestDir, bestCount, bridgedDir);
    }

    /// <summary>
    /// Resolves the prefix-derived self-team task directory for a UUID session
    /// (tasks/session-{first-8-hex}), returning its path and task-file count, or (null, -1)
    /// when the id is already a session-{id} name or the directory does not exist.
    /// </summary>
    private static (string? Dir, int Count) ResolvePrefixTaskDir(
        string sessionId,
        string tasksRoot)
    {
        if (sessionId.StartsWith("session-", StringComparison.Ordinal))
        {
            return (null, -1);
        }

        var dash = sessionId.IndexOf('-', StringComparison.Ordinal);
        var prefix = dash > 0 ? sessionId[..dash] : sessionId;
        if (prefix.Length == 0)
        {
            return (null, -1);
        }

        var prefixDir = Path.GetFullPath(Path.Combine(tasksRoot, "session-" + prefix));
        if (!PathHelper.IsUnderDirectory(prefixDir, tasksRoot) || !Directory.Exists(prefixDir))
        {
            return (null, -1);
        }

        return (prefixDir, Directory.GetFiles(prefixDir, "*.json").Length);
    }

    /// <summary>
    /// Collapses per-session self-team task directories into the session that owns them.
    /// Claude Code stores a session's tasks under tasks/session-{id}/ (an auto-created
    /// self-team list), which discovery surfaces as its own card — so a session appears
    /// twice: the real UUID card plus a session-{id} card holding the tasks. This attaches
    /// the tasks to the owning card (the one with the most tasks wins) and removes the
    /// duplicate. Owner resolution order: the team's leadSessionId, the UUID whose prefix the
    /// dir name carries, then the live session matched by cwd and boot time (a resumed session
    /// writes to a fresh list under a ghost-led self-team, which teammates may since have
    /// joined). That registry-linked list is the one the running session uses, so its counts
    /// replace the owner's outright instead of competing on size with the stale original.
    /// </summary>
    private async Task MergeSelfTeamCardsAsync(
        List<SessionInfo> sessions,
        CancellationToken cancellationToken)
    {
        var byId = new Dictionary<string, SessionInfo>(StringComparer.Ordinal);

        foreach (var session in sessions)
        {
            byId[session.Id] = session;
        }

        IReadOnlyList<LiveSession>? liveSessions = null;
        var toRemove = new HashSet<SessionInfo>();
        var bridgedOwners = new HashSet<SessionInfo>();

        foreach (var session in sessions)
        {
            if (!session.Id.StartsWith("session-", StringComparison.Ordinal))
            {
                continue;
            }

            var prefix = session.Id["session-".Length..];
            var teamConfig = await TryLoadTeamConfigAsync(session.Id, cancellationToken);

            var owner = ResolveOwnerCard(session, prefix, teamConfig, byId);
            var bridged = false;

            if (owner is null && IsSessionNamedTeam(teamConfig))
            {
                liveSessions ??= await LoadLiveSessionsAsync(cancellationToken);
                var ownerId = ResolveSelfTeamOwnerId(teamConfig, liveSessions);
                bridged = ownerId is not null && byId.TryGetValue(ownerId, out owner);
            }

            if (owner is null || ReferenceEquals(owner, session))
            {
                continue;
            }

            if (bridged)
            {
                CopyTaskCounts(owner, session);
                bridgedOwners.Add(owner);
            }
            else if (!bridgedOwners.Contains(owner) &&
                     !await IsOwnSupersededPrefixListAsync(owner, session, prefix, cancellationToken))
            {
                AttachRicherTaskCounts(owner, session);
            }

            toRemove.Add(session);
        }

        if (toRemove.Count > 0)
        {
            sessions.RemoveAll(toRemove.Contains);
        }
    }

    /// <summary>
    /// Determines whether a session-{prefix} card is the owner's own prefix-derived list and
    /// that list has been superseded, in which case its stale tasks must not land on the owner.
    /// </summary>
    private async Task<bool> IsOwnSupersededPrefixListAsync(
        SessionInfo owner,
        SessionInfo selfTeam,
        string prefix,
        CancellationToken cancellationToken)
    {
        var isOwnPrefix = owner.Id.Length > prefix.Length &&
                          owner.Id[prefix.Length] == '-' &&
                          owner.Id.StartsWith(prefix, StringComparison.Ordinal);

        return isOwnPrefix &&
               await IsPrefixListSupersededAsync(owner.Id, Path.Combine(claudeDir, "tasks", selfTeam.Id), cancellationToken);
    }

    /// <summary>
    /// Resolves the owning card for a session-{prefix} self-team dir via the team's
    /// leadSessionId, then the discovered UUID session whose id starts with the dir prefix.
    /// Returns null when neither is present (the caller then tries the live-session registry).
    /// </summary>
    private static SessionInfo? ResolveOwnerCard(
        SessionInfo selfTeam,
        string prefix,
        TeamConfig? teamConfig,
        Dictionary<string, SessionInfo> byId)
    {
        if (teamConfig?.LeadSessionId is { } leadId &&
            !string.Equals(leadId, selfTeam.Id, StringComparison.Ordinal) &&
            byId.TryGetValue(leadId, out var leadCard))
        {
            return leadCard;
        }

        if (prefix.Length > 0)
        {
            foreach (var candidate in byId.Values)
            {
                if (!candidate.Id.StartsWith("session-", StringComparison.Ordinal) &&
                    candidate.Id.Length > prefix.Length &&
                    candidate.Id[prefix.Length] == '-' &&
                    candidate.Id.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Copies the self-team card's task counts onto the owner card when they are richer,
    /// so the owning session reflects the tasks that live under its self-team dir.
    /// </summary>
    private static void AttachRicherTaskCounts(
        SessionInfo owner,
        SessionInfo selfTeam)
    {
        if (selfTeam.TaskCount > owner.TaskCount)
        {
            CopyTaskCounts(owner, selfTeam);
        }
    }

    /// <summary>
    /// Copies the self-team card's task counts onto the owner card.
    /// </summary>
    private static void CopyTaskCounts(
        SessionInfo owner,
        SessionInfo selfTeam)
    {
        owner.TaskCount = selfTeam.TaskCount;
        owner.Pending = selfTeam.Pending;
        owner.InProgress = selfTeam.InProgress;
        owner.Completed = selfTeam.Completed;
        owner.Progress = selfTeam.Progress;

        if (selfTeam.PeakTaskCount > owner.PeakTaskCount)
        {
            owner.PeakTaskCount = selfTeam.PeakTaskCount;
        }
    }

    /// <summary>
    /// Given an auto-created self-team config, returns the id of the live interactive session
    /// that owns it — same working directory, started within the boot window of the team's
    /// creation — or null. Bridges a resumed session whose team leadSessionId points at a
    /// now-ghost id that no longer maps to a discoverable session.
    /// </summary>
    private static string? ResolveSelfTeamOwnerId(
        TeamConfig teamConfig,
        IReadOnlyList<LiveSession> liveSessions)
    {
        if (teamConfig.CreatedAt is not { } createdAt)
        {
            return null;
        }

        var teamCwd = teamConfig.Members is { Count: > 0 } members ? members[0]?.Cwd : null;
        teamCwd ??= teamConfig.WorkingDir;
        if (string.IsNullOrEmpty(teamCwd))
        {
            return null;
        }

        // Match on cwd + boot-time proximity only. The team's createdAt is stamped at the
        // owning session's boot, so the closest same-cwd session within the window is the
        // owner regardless of its kind (interactive, bg, …) — filtering by kind wrongly
        // excludes background sessions that legitimately own a task list.
        string? best = null;
        var bestDelta = long.MaxValue;

        foreach (var live in liveSessions)
        {
            if (live.SessionId is null ||
                !string.Equals(live.Cwd, teamCwd, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var delta = System.Math.Abs(live.StartedAt - createdAt);
            if (delta <= SelfTeamBootWindowMs && delta < bestDelta)
            {
                best = live.SessionId;
                bestDelta = delta;
            }
        }

        return best;
    }

    /// <summary>
    /// Reads Claude Code's live-session registry (~/.claude/sessions/{pid}.json), cached for
    /// 5 seconds. Used to match an auto-created self-team back to the live session that owns it.
    /// </summary>
    private async Task<IReadOnlyList<LiveSession>> LoadLiveSessionsAsync(
        CancellationToken cancellationToken)
    {
        const string cacheKey = "live-sessions";
        if (cache.TryGetValue(cacheKey, out IReadOnlyList<LiveSession>? cached) && cached is not null)
        {
            return cached;
        }

        var result = new List<LiveSession>();
        var sessionsDir = Path.Combine(claudeDir, "sessions");
        if (Directory.Exists(sessionsDir))
        {
            foreach (var file in Directory.GetFiles(sessionsDir, "*.json"))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(file, cancellationToken);
                    var entry = JsonSerializer.Deserialize<LiveSession>(json, jsonSerializerOptions);
                    if (entry?.SessionId is not null)
                    {
                        result.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    // Skip malformed registry entries
                }
                catch (IOException)
                {
                    // Skip locked files
                }
            }
        }

        cache.Set(cacheKey, (IReadOnlyList<LiveSession>)result, TimeSpan.FromSeconds(5));
        return result;
    }

    private static string? ProjectDisplayName(string? projectPath)
        => string.IsNullOrEmpty(projectPath)
            ? null
            : Path.GetFileName(projectPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

    private bool PlanExistsForSession(string? slug)
    {
        if (string.IsNullOrEmpty(slug))
        {
            return false;
        }

        var plansDir = Path.Combine(claudeDir, "plans");
        if (!Directory.Exists(plansDir))
        {
            return false;
        }

        // Exact match by slug (plan files are always named after slugs)
        var slugFile = Path.Combine(plansDir, $"{slug}.md");
        if (File.Exists(slugFile))
        {
            return true;
        }

        // Prefix match for agent-specific plan variants (e.g., "my-slug-agent-1.md")
        return Directory.GetFiles(plansDir, $"{slug}*.md").Length > 0;
    }

    /// <summary>
    /// What a newest-first transcript tail scan found: the latest cwd, git branch, goal event
    /// and title of each kind.
    /// </summary>
    private sealed class TailMetadata
    {
        public string? Cwd { get; set; }

        public string? GitBranch { get; set; }

        public string? Goal { get; set; }

        public bool SawGoal { get; set; }

        public string? CustomTitle { get; set; }

        public string? AiTitle { get; set; }

        public string? AgentName { get; set; }

        public bool CoversTitleWindow { get; init; }

        public bool HasTitle
            => CustomTitle is not null || AiTitle is not null || AgentName is not null;
    }
}