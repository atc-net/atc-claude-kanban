# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

A .NET 10 dotnet tool that serves a real-time Kanban dashboard for monitoring Claude Code agent tasks, sessions, and subagents. It watches `~/.claude/` directories, broadcasting changes via Server-Sent Events to a browser-based board.

## Build & Test

```powershell
# Build (Release mode enforces all analyzer rules as errors)
dotnet build -c Release

# Run tests (433 tests across 23 test classes)
dotnet test

# Run the dashboard locally
dotnet run --project src/Atc.Claude.Kanban -- --open

# Custom port
dotnet run --project src/Atc.Claude.Kanban -- --port 8080

# Point at a synthetic fixture instead of ~/.claude (used to regenerate README
# screenshots without real session data — see scripts/seed-demo-fixture.ps1)
dotnet run --project src/Atc.Claude.Kanban -- --dir <path>
```

## Repository Structure

```
src/Atc.Claude.Kanban/
  Program.cs                    # Entry point, CLI args, auto-port discovery, WebApplication wiring
  CliOptions.cs                 # Parsed CLI argument record
  EndpointDefinitions/          # Atc.Rest.MinimalApi IEndpointDefinition implementations
    SessionEndpointDefinition   # /api/sessions, /api/sessions/{id}, /api/sessions/{id}/agents, /api/sessions/{id}/messages,
                                #   /api/sessions/{id}/messages/{uuid}/image/{blockIndex}, /api/sessions/{id}/tool-stats, /api/sessions/{id}/usage,
                                #   /api/sessions/{id}/task-timeline
    TaskEndpointDefinition      # /api/tasks/all, PUT/DELETE/POST task operations
    TeamEndpointDefinition      # /api/teams/{name}
    ProjectEndpointDefinition   # /api/projects
    PlanEndpointDefinition      # /api/plans/{slug}, /api/plans/{slug}/open
    SubagentEndpointDefinition  # /api/sessions/{id}/subagents, /api/sessions/{id}/subagents/{agentId}/messages
    SseEndpointDefinition       # /api/events (SSE), /api/version, /api/cache/clear
    UtilityEndpointDefinition   # /api/open-folder, /api/open-in-editor
  Contracts/
    Models/                     # ClaudeTask, SessionInfo, TeamConfig, SubagentInfo, MessageEntry, SessionTokenUsage,
                                #   AnswerPayload/AnswerQuestion/AnswerOption (AskUserQuestion), MessageImage, etc.
    Events/                     # SseNotification, FileChangeEvent
    Responses/                  # ErrorResult, UpdateResult, ToolStatsResponse/ToolStat, UsageResponse/UsageRow, etc.
    Parameters/                 # [AsParameters] records (SessionIdParameters, UserImageParameters, etc.)
  Helpers/
    PathHelper                  # Path traversal prevention (shared by TaskService, PlanService)
    TokenCostCalculator         # Model-aware token cost calculation (Opus/Sonnet/Haiku pricing)
    ContextWindowResolver       # Context-window size (200K or 1M) from a model id
    TranscriptTailReader        # Widening JSONL tail reads + unparsed skip of bookkeeping lines
  Extensions/                   # ServiceCollectionExtensions, WebApplicationExtensions
  Services/
    SessionService              # Session discovery from tasks/ + metadata from projects/, snapshots
    TaskService                 # Task CRUD, dependency validation, notes, snapshots
    TeamService                 # Team config reading with 5s cache TTL
    PlanService                 # Plan markdown reading
    SubagentService             # Subagent JSONL transcript parsing from projects/
    MessageService              # JSONL tail-reading for session/subagent conversation messages
    SessionActivityService      # Activity status (thinking/waiting/idle/error) + token usage (incl. latest-turn context size) from JSONL
    ToolStatsService            # Per-session tool-call aggregation (success/failed/rejected, output-impact) from JSONL
    TaskTimelineService         # Per-task in-progress segments from TaskCreate/TaskUpdate results, incremental JSONL scan
    UsageService                # Per-participant token/cost breakdown (lead session + each subagent), composes SessionActivityService + SubagentService
    CompactPointTracker         # Learns per model where Claude Code auto-compacts, from compact_boundary entries
    ClaudeDirectoryWatcher      # BackgroundService with 4 FileSystemWatchers (extension-filtered)
    SseClientManager            # SSE client connection manager (singleton)
  UpdateCheck/
    Services/                   # UpdateCheckService (BackgroundService), logger messages
  wwwroot/
    index.html                  # Single-page Kanban + Timeline dashboard (embedded resource)
    images/icon.png             # ATC logo (favicon + sidebar)
  GlobalUsings.cs               # All using directives centralized here
test/Atc.Claude.Kanban.Tests/
  Helpers/                      # PathHelper, MockHttpMessageHandler, TranscriptTailReader, TokenCostCalculator, ContextWindowResolver
  Services/                     # SessionService, TaskService, TeamService, SubagentService,
                                # MessageService, SessionActivityService, PlanService,
                                # SseClientManager, UpdateCheckService, ToolStatsService, UsageService, TaskTimelineService,
                                # CompactPointTracker tests
scripts/
  seed-demo-fixture.ps1         # Materializes a synthetic ~/.claude tree for reproducible README screenshots (run with --dir)
```

## Architecture

- **ASP.NET Core Minimal APIs** with `Atc.Rest.MinimalApi` endpoint definitions
- **FileSystemWatcher** + `System.Threading.Channels` for event-driven file monitoring
- **Server-Sent Events** via `Results.Stream` with raw UTF-8 byte writes (NOT StreamWriter — Kestrel disallows synchronous Flush)
- **Heartbeats** via `Task.Delay` (NOT PeriodicTimer — can't call WaitForNextTickAsync concurrently)
- **Async service layer** — all file I/O uses `ReadAllTextAsync`/`WriteAllTextAsync`
- **IMemoryCache** with TTL expiration (10s sessions, 5s teams, 5s messages, 5s activity)
- **Embedded static files** via `ManifestEmbeddedFileProvider`
- **JSONL tail-reading** — seeks from end to avoid loading entire files. Messages use a 64KB adaptive buffer. Activity status (32KB), session metadata `cwd`/`gitBranch`/titles (16KB, widening to at least 64KB while no title is in view) and an agent's result (5KB) start small and widen through `TranscriptTailReader.ScanAsync`, doubling up to 1MB until the window holds what they look for. Lines that open with `{"type":"<name>"` where the name is not a conversation type (`assistant`, `user`, `progress`, `attachment`, `system`, `error`) are skipped unparsed (`IsBookkeepingLine`). The skip is for conversation scans only: a scan that wants `ai-title`, `custom-title`, `cost-state` or another bookkeeping type must match that line itself
- **Activity status derivation** — uses conversation entry timestamps (not file mtime) to detect thinking/waiting/idle/error states; hooks writing progress entries don't reset the timer. For a session with a live registry entry, the registry's `status` (Claude Code's own session state: `busy`/`waiting`/`idle`) is combined in (`ApplyRegistryStatus`, applied in `ApplyRunningStateAsync`). `busy` reads `thinking` and `waiting` reads `waiting`, because the transcript cannot tell a tool call that is still running from one waiting for permission: both are a `tool_use` with no result, and a Bash call over 15s read as `waiting`. `idle` turns a transcript `thinking` into `idle`. An `error` always comes from the transcript. Only an entry with a pid (so its process was checked) contributes its status; a pid-less entry still sets `isRunning` but cannot pin a session to `thinking`
- **Token cost calculation** — `TokenCostCalculator` holds Anthropic's published list prices for every model, each with its own input, five-minute cache-write, one-hour cache-write, cache-read and output figure. A model id resolves to the longest matching entry, so a version always beats its family, and an unrecognised id falls back to the current model of whatever family it names. Three things make a shared multiplier wrong and are the reason prices are per model: cache reads are a tenth of input on most models but a twentieth on Opus 5.5 and Sonnet 5.5 and a fortieth on Fable/Mythos 5.1 and 5.2; Opus 4 and 4.1 cost three times Opus 4.5 and later; and Haiku 5.5 is tiered by prompt size. Cache writes are priced per lifetime from `usage.cache_creation` (`ephemeral_1h_input_tokens` at the one-hour price, twice input; the rest of the flat `cache_creation_input_tokens` at the five-minute price), and Haiku 5.5 uses the sub-100K tier, since cost is computed from per-model totals rather than per request
- **Context-window size** — the latest turn's prompt tokens (`SessionTokenUsage.ContextTokens` = input + cache_read + cache_creation of the last `usage` block with a non-zero prompt, overwritten per turn), and that turn's model (`ContextModel`). The window (`ContextWindowTokens`) comes from the model id through `ContextWindowResolver`: 1M for every current model and every Opus and Sonnet since 4.6, and for any Claude id it does not list; 200K only for the older models it lists (Opus 4.5/4.1/4, Sonnet 4.5/4, Haiku 4.5, Claude 3). A context above 200K still promotes the result to 1M
- **Auto-compact point** — Claude Code compacts a conversation by itself well before a 1M window fills, so `SessionTokenUsage.CompactAtTokens` says where. `CompactPointTracker` (singleton) learns it per model from `system`/`compact_boundary` entries with `compactMetadata.trigger == "auto"`, which the usage scan collects (`TryReadCompaction`, byte-filtered on `"subtype":"compact_boundary"`, checked before the `"usage"` skip because a boundary line has no usage block). Each is attributed to the model of the turn before it, deduped by the entry's `uuid`, and the point is the median `preTokens` of the model's 10 latest, or null with fewer than 3. `CompactAtTokens` is set on every read, cache hits included, because the point is learned across transcripts while one transcript's cached usage stays the same. `UsageResponse` carries the lead's window and compact point for the modal
- **Per-participant usage** — `UsageService` composes the lead session's usage with each subagent's transcript usage (`SessionActivityService.GetTokenUsageForPathAsync`) for the Session Usage modal. Usage is bucketed per model so a session that switches models mid-run (e.g. Opus 4.7→4.8) is priced per model and shows a `models[]` breakdown under the participant row. When the lead transcript has a `cost-state` entry, the modal's total is Claude Code's recorded figure (`costIsRecorded`), and what it covers beyond the participant estimates gets an `other` row, "Other calls (titles, compaction, …)"
- **Tool statistics** — `ToolStatsService` scans the session JSONL once, correlating `tool_use` with `tool_result`; "rejected" is detected from the line-level `toolUseResult` string (not the block content)
- **Task timeline** — `TaskTimelineService` reads the line-level `toolUseResult` of task tool results: `{success, taskId, statusChange:{from,to}}` for updates and `{task:{id,subject}}` for creates, stamped with the line's `timestamp`. Entering `in_progress` opens a segment and leaving it closes it, so a reopened task gets one segment per run. Lines are byte-filtered for `"statusChange"` / `"toolUseResult":{"task":` before parsing, and each transcript keeps its scan state (offset + histories) so later calls read only appended bytes; a 40MB transcript scans cold in ~60ms, then ~1ms

## Known Pitfalls

- **`System.Math.Round`** must be fully qualified — `Atc.Math` namespace conflict shadows `Math.Round`
- **`System.Console.WriteLine`** must be fully qualified — `Atc.Console` namespace conflict shadows `Console`
- **AsyncFixer02** false positives on in-memory LINQ chains after `await` — suppress with `#pragma warning disable AsyncFixer02`
- **SSE must use unnamed events** (no `event:` line) — `EventSource.onmessage` only receives unnamed events
- **SSE must write raw UTF-8 bytes** to `Stream` — `StreamWriter` with `AutoFlush = true` triggers synchronous `Flush()` which Kestrel rejects
- **JSON options via DI** — use `Atc.Serialization.JsonSerializerOptionsFactory.Create()` registered as singleton, never allocate `JsonSerializerOptions` per-request
- **Session/task snapshots** — `ConcurrentDictionary` caches keep sessions and tasks visible after Claude Code deletes task directories; cleared on page reload via `POST /api/cache/clear`
- **File watcher extension filtering** — tasks/teams fire on `.json`, projects on `.jsonl`, plans on `.md` only; other file types are ignored to avoid spurious SSE events
- **Task writes replace, never truncate** — `WriteTaskFileAsync` writes to `<file>.<pid>.<seq>.tmp` beside the target and moves it over, because Claude Code reads these files while we write them and an in-place write truncates first. The move is retried (10 attempts, backing off) since Windows reports a sharing violation rather than waiting when the target is open, and the temp file is removed in a `finally` so a failed write cannot leave a `.tmp` the board would read as a task
- **A resumed session writes to a new task list** — on resume Claude Code starts a fresh list under a `session-{prefix}` team whose `leadSessionId` is a ghost id (no transcript), while the session keeps its original transcript id and its old `session-{own prefix}` list goes stale. Only the live-session registry (cwd + boot time) links them. That bridged list wins outright, for the card counts and for the task list, whatever its size. The bridge is gated on the team's `session-` name rather than `IsAutoSelfTeam`, because teammates joining the team don't change its owner. The link only lasts while the session runs: at exit the registry entry and the team config are removed. What still marks the old list as stale afterwards is the transcript, which records a successful `TaskCreate` issued after that list's directory last changed (`HasTaskCreateAfterAsync`, backward scan cached per transcript). Such a list is never shown or counted for its session
- **Empty orphan lists are hidden** — Claude Code leaves `tasks/session-{8 hex}` behind (only `.lock` / `.highwatermark`) whenever a list is emptied, most often the list a resumed session wrote to under an id with no transcript. A card for one that has no task files, no team config, no owner and no subagents is dropped after the snapshot step (`RemoveEmptyOrphanTaskLists`), so snapshot-restored progress still shows. Only that exact naming qualifies; other ids keep the "empty task dir still gets a card" behaviour
- **Task timestamps** — Claude Code task JSON files don't store `createdAt`/`updatedAt`; enriched at read time from `File.GetCreationTimeUtc`/`File.GetLastWriteTimeUtc`
- **Blocked badge** — must check actual status of blocking tasks, not just presence of `blockedBy` array (completed blockers should clear the badge)
- **An agent's result is whichever record comes last** — `FindLastAgentResult` scans a transcript tail backwards and takes the newest of an assistant text block and a `SubagentHandback` / `StructuredOutput` call. Background agents end on `SubagentHandback` (its `input.message` holds the report), so preferring assistant text would show mid-run narration as the result. The scan reads 5KB first and widens (doubling, up to 1MB) only while the window holds no result, which happens whenever the hand-back line alone is larger than 5KB — in practice it usually is — or bookkeeping lines follow it
- **Auto-port** — probes port availability with `TcpListener` before building the app; explicit `--port` fails fast with a styled error
- **JSONL pre-filter guard** — all JSONL parsers check `line[0] != '{'` before calling `JsonDocument.Parse` to avoid first-chance `JsonReaderException` spam from partial lines after tail seeks
- **Activity status uses conversation timestamps** — file mtime is unreliable for elapsed time because Claude Code hooks write progress entries that reset the mtime; the `timestamp` field inside the last `assistant`/`user` JSONL entry is used instead
- **Only conversation entries may decide activity status** — Claude Code appends bookkeeping entries after every turn (`attachment`, `last-prompt`, `ai-title`, `mode`, `permission-mode`, `atis-latch`…), so the last line of a live transcript is almost never a conversation entry. `IsStatusSignalType` allowlists `assistant`/`user`/`progress`; reading the newest line of any type reported every running session as `idle`. Keep it an allowlist — a denylist breaks again the next time a new sidecar type appears
- **Never size a tail read on the assumption that conversation entries are near the end** — since Claude Code 2.1.300 transcripts hold bookkeeping lines written after the conversation that are far larger than any fixed window: `api-request-blob` (whole request bodies, over 1MB), `api-request-shape` (~80KB), and large tool results. With fixed 32KB/16KB windows a working session read `idle` at about 17% of moments and the branch fell back to the session's first. Use `TranscriptTailReader.ScanAsync`, and skip bookkeeping lines by prefix rather than parsing them on every poll
- **In-flight work stays live for the full 60s idle window** — a model turn pauses longer than the 15s thinking threshold between transcript writes, and the frontend polls activity on a similar interval, so classifying only inside the shorter window made a busy session flicker to `idle`. A finished `text` answer is the exception: it reads `waiting` only under 15s, then goes quiet
- **Session recency comes from the transcript** — `ModifiedAt` is advanced to the transcript's last-write time wherever that is newer (`ApplyTranscriptRecency`), because task files and subagent directories stop changing while a conversation continues. It never moves backwards, so a resumed transcript cannot make a fresh task list look stale. The sidebar requests only the 20 most recent and filters by project client-side, so a stale timestamp hides a session entirely
- **Transcripts can shrink** — Claude Code can trim a transcript in place (`CLAUDE_CODE_TRANSCRIPT_LOCAL_GC`), so every per-transcript offset or floor kept between calls must reset when the file is shorter than it: the task-timeline scan restarts from 0, and `HasTaskCreateAfterAsync` drops the floor its last scan left (checked against the open stream's length)
- **Task ids are reused** — Claude Code numbers a refilled list from 1 again, and a resumed session's new list does too, so a TaskCreate result resets that id's timeline history (and `deleted` drops it). A create result has only `id` + `subject`; a `task` object with a `status` is a read and must not reset anything. Failed updates (`success:false`) are ignored
- **Message panel tool result correlation** — `tool_use.id` from assistant messages is matched to `tool_result.tool_use_id` from user messages in a single-pass JSONL scan
- **Update check** — `UpdateCheckService` (BackgroundService) asks nuget.org for a newer version 500ms after startup with `CliUpdateCheckHelper.TryGetNewerVersionAsync` (Atc.Console.Spectre) and a `NugetFeedClient` (Atc) over an `IHttpClientFactory` client, within a 10s budget; nothing waits for it. The current version is `CliHelper.GetCurrentVersion()` (the entry assembly's four-part file version), shown with three parts; a development build (1.0.0.0) is not checked. A newer version is written to the console with `CliUpdateCheckHelper.WriteUpdateAvailable` (a Spectre panel with the `dotnet tool update -g atc-claude-kanban` command) and broadcast as an SSE `version-update` with `currentVersion` and `latestVersion`, which `index.html` shows in `#update-banner`. There is no disk cache and no automatic `dotnet tool update`: a running tool cannot be updated. Turned off by `--no-update-check`, or by `ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK` or `CI` set to `1`/`true` (`CliUpdateCheckHelper.IsUpdateCheckDisabled`, checked when the service is registered). Do not use `CliUpdateCheckHelper.CheckForUpdatesAsync(args, …)`: it does nothing when there are no arguments, which is the normal launch. `SseClientManager` replays pending version-update to late-connecting clients via `pendingVersionUpdate` field
- **Context tokens are latest-turn, not cumulative** — `ContextTokens` is overwritten per `usage` block so it ends on the most recent turn; the cumulative `InputTokens`/`CacheReadTokens` totals are much larger (cache read repeats the context every turn) and must NOT be used for the context-window bar
- **Context-window size comes from the model id, not the transcript** — the JSONL has no window-size field. Keep `ContextWindowResolver` in step with Anthropic's models overview: list only the 200K models, and key Opus 4 and Sonnet 4 on their dated ids (`opus-4-2025`, `sonnet-4-2025`), because a bare `opus-4` would also catch any later 4.x id and draw it against 200K. The frontend's own >200K rule in `contextWindowLimit` is only the fallback for a response without `contextWindowTokens`
- **The auto-compact point is learned, never hard-coded** — it moves with the model, the Claude Code version and the user's own setting: automatic compactions on Opus 5.5 ranged from about 200K to 970K across versions, and settled at about 367K on Claude Code 2.1.336 and later (median of the latest 10 as of 2026-12-14). A successor transcript repeats its parent's `compact_boundary` entry at its head, with the same `uuid` and before any turn, so dedupe on the `uuid` and skip a boundary with no turn before it. It is learned only from transcripts the dashboard has scanned, so a session's marker can appear a poll later than its bar
- **No rate-limit data** — upstream's rate-limit footer reads `rate_limits` from a plugin-written context-status source we don't have; there is no rate-limit info in the JSONL transcripts, so that feature is not portable as-is
- **Usage blocks must be deduped by `message.id`** — a multi-block assistant turn is written as several JSONL lines that all repeat the same `message.id` and the same `usage` object; counting every line double-counts (often 2×+). `AccumulateTokenUsageAsync` skips a line once its `message.id` is seen. Lines without a `message.id` (e.g. synthetic test fixtures) are always counted
- **Input/output come from `usage.iterations[]`** — one assistant message can span several internal API requests; the top-level `usage.input_tokens`/`output_tokens` only reflect the last one, so they undercount input massively (160×+ in practice). When `usage.iterations[]` has >1 entry, input/output are summed across it. Cache read/creation are per-message (identical across iterations) and are taken from the top-level, NOT summed. `ContextTokens` also uses the top-level input (one turn's prompt), not the iteration sum
- **Recorded cost comes from `cost-state`, the estimate is the fallback** — Claude Code appends a `cost-state` bookkeeping entry (`totalCostUSD`, `hasUnknownModelCost`, per-model `modelUsage`) in the block it writes when a run ends or pauses (after a `turn_duration` or `away_summary`), and the last one wins. Its total carries over when the session is resumed in the same transcript, but it is not rewritten while the resumed run works, so a running session can bill thousands of lines past it (one covered only about two thirds of its session). `AccumulateTokenUsageAsync` keeps the last such line while it reads the transcript, drops it when a later line adds billed tokens (`ScanUsageLine`), and sets `SessionTokenUsage.RecordedCostUsd`, which the sidebar shows (no `~`). It is null when there is no entry, a billed turn follows it, or `hasUnknownModelCost` is true, and then the list-price estimate is shown. The estimate, with one-hour cache writes priced separately, reads a median of about 95% of the recorded figure (before the split, about 69%); the rest is title generation, compaction and other calls that never reach a transcript. In the transcripts checked (2026-12-11: 1 `/clear`, 3 `/resume`, 9 compaction successors, 75 unlinked), the total did not carry over from a linked transcript: linked ones read the same estimate-to-recorded ratio as unlinked ones (0.86–0.94 against a 0.95 median), where a carried-over total would read near half
- **`cost-state` already includes subagents — never add subagent cost to it** — it is per session, and no subagent transcript has one. `UsageService` replaces the sum of the participant rows with it instead of adding to it, and shows no `other` row when it is below that sum (the estimate can run a few percent over)
- **Git branch is the latest, not the first** — a session switches branch as it works (merge, then carry on from `main`), so `gitBranch` is last-write-wins in the head scan and the tail scan supersedes it, like `cwd`. A full transcript also overrides the `sessions-index.json` value, which records the branch the session started on
- **Session title fallback** — `SessionService.ExtractJsonlFields` resolves the title in priority order custom-title → ai-title → agent-name (the latter two are emitted by background "claude agents" sessions); values starting with `<` are skipped and never erase an earlier value. Within a kind the latest wins: Claude Code re-appends its title lines as a session runs, regenerates the `ai-title`, and writes a rename as a new `custom-title`. The head scan overwrites per kind and the tail scan (`TryApplyTailTitle`, matched before the bookkeeping skip because title lines are bookkeeping) supersedes it. The latest title always sits within 64KB of the end (`TitleTailReadSize`), so the tail read widens that far for one and no further. The live registry's `name` is not used: an `auto` name equals the latest `ai-title`, and a `derived` one appears only on entries with no transcript
- **Keyboard shortcuts must not hijack modifier combos** — the global keydown handler matches single keys (`f`, `a`, `r`, `c`, `i`, `p`…); it returns early for Ctrl/Cmd/Alt combos (except the owned Ctrl+D) so browser shortcuts like Ctrl+F still work
- **User image attachments are fetched lazily** — `MessageEntry.Images` carries only `{blockIndex, mediaType}`; bytes are served on demand by `GET /api/sessions/{id}/messages/{uuid}/image/{blockIndex}` so base64 data never bloats the message-list payload

## Coding Conventions

- **.NET 10**, C# 14, `.slnx` solution format
- **ATC coding rules** (atc-net/atc-coding-rules) — `TreatWarningsAsErrors` in Release
- **All using directives in GlobalUsings.cs** — do NOT add per-file usings
- **No underscore-prefixed fields** (SA1309) — use `this.field = field` in constructors
- **One type per file** (MA0048) — file name must match type name
- **Expression body** for single-return methods
- **No abbreviations** in variable names (use `client` not `kvp`, `entry` not `e`)
- **XML documentation** on all public types and members — always multi-line `<summary>` format
- **Endpoint pattern** — `TypedResults` with `Results<T1,T2>` return types, `[AsParameters]` records for route/query binding, `[FromServices]` for DI services
- **Conventional commits**: `feat:`, `fix:`, `chore:`, `docs:`
- **Do NOT modify .editorconfig files** — fix code to comply with rules
- **Versioning** — managed by release-please via `Directory.build.props`

## Frontend Conventions

- **Delegated event listeners** — use `data-action` attributes, not inline `onclick` handlers
- **Log gating** — use `log.debug()`/`log.error()` wrapper (only logs on localhost/127.0.0.1)
- **One light-theme predicate** — `isLightTheme()` is the only correct answer to "which palette is on screen". The `light` class is set only when a theme was chosen explicitly; with no saved preference the CSS follows `prefers-color-scheme`, so a bare `classList.contains('light')` reports dark while the page renders light. Every consumer (theme icon, highlight.js stylesheet swap, mermaid init, the toggle itself) must call it rather than re-deriving
- **Single file** — all CSS/HTML/JS in `wwwroot/index.html` (deliberate: simplifies embedded resource distribution)
- **All browser storage goes through `storage`** — `storage.getItem`/`setItem`/`removeItem` wrap `localStorage`, which throws outright when site data is blocked by policy or in a private window, and when the quota is full. Several preference reads run while the page is still being set up, so a direct call there blanks the board instead of losing one setting. Never call `localStorage` directly outside the wrapper
- **localStorage persistence** — user preferences survive page reloads: theme, view, notifications, archived expanded, message panel open state, collapsed project groups (`collapsedGroups`), pinned sessions (`pinnedSessions`)
- **View toggle** — Kanban vs Timeline views with `currentView` state; both render on data updates, visibility controlled by `applyView()`
- **Timeline bars are runs, not file times** — `renderTimeline` draws one bar per in-progress run from `/api/sessions/{id}/task-timeline`, a growing bar for the open run, and a faint dot at creation for a task not started. It renders at once from what `taskTimelines` already holds and re-renders when `refreshTaskTimelines` brings something new (one request in flight per session, a stale flag refetches once), so opening it never waits on the network. The task file has the final say on current status: a run opened or closed outside the transcript (board drag-drop, a teammate) is opened or closed at the file's last write, and a completed task with no recorded run falls back to file created→updated, labelled approximate. An open run only grows while its session `isRunning`; otherwise it ends at the session's `modifiedAt` and is drawn grey, because a stopped agent leaves its task `in_progress` forever. `renderTimeline` refreshes then draws; a fetch landing only schedules `drawTimeline` (one `requestAnimationFrame`), so responses never trigger more fetches. The 15s poll re-renders it so running bars grow
- **Notification API** — request permission on first bell-icon click; `previousTaskStatuses` Map tracks `in_progress → completed` transitions
- **Web Audio API** — synthesized chime (C5 523Hz + E5 659Hz sine waves), no audio files
- **Message panel** — toggleable right-side panel (Shift+L or toolbar icon) showing session JSONL conversation log with tool parameter badges and clickable file paths
- **Tool detail modal** — clicking a tool entry opens its full arguments via `renderToolParamsHtml` (objects/JSON-string args pretty-printed); the server sends object args as raw JSON strings (`GetRawText`), so the renderer detects and re-formats them. AskUserQuestion entries also render captured answers (`renderAnswerPayloadHtml`). Tool inputs are stashed in a per-render `toolDetailCache` keyed by uuid/toolUseId (not embedded in DOM attributes)
- **Session log line dedup** — `toolDetailText` strips a redundant leading tool-name prefix from line 2 of a tool entry (line 1 already shows the name); the line is hidden when nothing remains
- **Live vs active** — `isSessionLive()` means "doing something right now" and is the only thing allowed to drive the pulse dot; it reads `activityStatus` and active subagents, never task state, because an agent that stops leaves its task marked `in_progress` forever. `isSessionActive()` is wider (live, or holding running work) and drives the project-group count and auto-expand. Open tasks only count as running work while `isRunning` is true (`hasRunningWork()`): the backend sets it from the live-session registry (`~/.claude/sessions/{pid}.json`, matched by session id or a team's lead id, ignoring entries whose process has exited). Without it, a stopped session's leftover `pending`/`in_progress` tasks kept it in "Active Only" and exempt from archiving forever. The all-tasks board applies the same "Active Only" rule (`isShownWhenActiveOnly`) so it agrees with the sidebar
- **Activity status indicators** — green border (thinking), amber border (waiting), red border (error) on sidebar sessions; derived from JSONL tail-read
- **Project grouping** — `renderGroupedSessionsHtml` groups non-archived sessions by project under collapsible `.project-group-header`s with an active/total count (`isSessionActive`); collapsed state persists in localStorage (`collapsedGroups`). Flat list while searching or when no session has a project
- **Session picker (Shift+P)** — filterable jump list over every loaded session, matching name, project folder, full path, branch and id. Ranking is `rankSessionsForPicker` (pure, so it can be exercised standalone): better match class first, then recency. Bound on `e.code === 'KeyP'` so it stays on the same physical key across layouts, and checked *before* the bare `p` bindings, which match `'P'` too. Choosing a session expands its collapsed section; `renderSessions` already force-includes the selected session, so a pick hidden by the current filter still shows
- **Session pinning** — pin toggle on each row lifts the session into a collapsible "Pinned" group at the top (`pinnedSessionIds`, persisted as `pinnedSessions`); `getSessionItems` excludes items in collapsed groups for keyboard nav
- **Context-window bar** — per-row bar from `tokenUsage.contextTokens` against `contextWindowTokens`, labelled `{context}/{window}`. `contextGauge` builds it for the sidebar and the usage modal alike. When `compactAtTokens` is known, a thin marker sits at that point and the colour follows context as a share of it (green below 70%, amber to 90%, red above), with "Auto-compact at ~{point}" in the tooltip; without it, the colour follows the share of the window (amber from 50%, red from 80%)
- **Token/cost display** — accumulated token counts and cost per session in sidebar: Claude Code's recorded cost (`recordedCostUsd`) when the transcript has one, else the model-aware estimate prefixed `~`; the tooltip says which
- **Session Usage & Tool Statistics modals** — pie-chart and bar-chart icons in the session info modal open `/api/sessions/{id}/usage` (lead + per-subagent model/cost) and `/api/sessions/{id}/tool-stats` (sortable per-tool table)
- **Drag-drop** — task cards are `draggable="true"`, drop on kanban columns to change status
- **Scratchpad** — per-session notes modal (N key or toolbar icon), localStorage persistence with 500ms debounce
- **Resizable panels** — drag handle on message panel edge, width persists in localStorage
- **Open-in-editor** — clickable file paths in message log open in VS Code via `POST /api/open-in-editor`
- **Wake detection** — heartbeat timer detects system sleep (>30s drift) and refreshes stale UI
- **Latest-activity card** — a session with no tasks shows its last few transcript entries (tool calls / assistant text, via `/api/sessions/{id}/messages?limit=4`) in the In Progress column, since agents often work without the task tools; refreshed by `refreshLatestActivity()` on session switch, SSE refresh and the 15s poll. Clicking it opens the session log
- **Activity polling** — unconditional 15s poll ensures status transitions are picked up even without SSE events
