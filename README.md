# Atc.Claude.Kanban

Real-time Kanban dashboard for monitoring [Claude Code](https://docs.anthropic.com/en/docs/claude-code) agent tasks, sessions, and subagents through a browser-based board.

<p align="center">
  <img src="docs/overview-dark.png" alt="Dashboard overview — dark theme" width="900">
</p>

**Board & tasks**

- 📊 **Real-time Kanban board** — tasks flow Pending → In Progress → Completed as Claude works
- 📈 **Timeline view** — horizontal bars of task durations, colored by status, with hover tooltips
- 🖱️ **Drag-drop** — move tasks between columns by dragging
- 🔗 **Task dependencies** — visual blockedBy/blocks relationships with smart badge clearing
- 📦 **Auto-archive** — stale sessions (>7 days, no active tasks) collapse into an "Archived" section
- 🚫 **Session dismiss** — temporarily hide sessions from the active list without deleting them

**Sessions & sidebar**

- 🗂️ **Project grouping** — sessions grouped by project under collapsible headers with active/total counts; sections auto-expand when active work lands in them
- 📌 **Session pinning** — pin sessions to a collapsible group at the top (persisted)
- 🎯 **Activity status** — thinking/waiting/idle/error indicators per session, derived from JSONL
- 🏁 **Session goals** — an active `/goal` condition surfaces as a card subtitle and in the session info modal
- 🧮 **Context-window meter** — per-session bar showing how full the model's context window is, with a marker where Claude Code auto-compacts
- 💰 **Token & cost tracking** — accumulated token usage and model-aware cost per session
- 🔍 **Fuzzy search** — across sessions, tasks, descriptions, and project paths
- 📓 **Scratchpad** — per-session notes with localStorage persistence and a sidebar badge

**Insight panels**

- 💬 **Session message log** — transcript with full tool-argument detail (incl. MCP), AskUserQuestion answers, and image attachments
- 💵 **Usage breakdown** — token/cost split across the lead session and each subagent, by model
- 🔧 **Tool statistics** — tool-call counts with success / failed / rejected breakdown and output-impact share
- 📝 **Plan viewer** — view and open Claude Code plans with Mermaid.js diagram rendering

**Agents & teams**

- 🤖 **Agent teams** — color-coded team members, owner filtering, member badges
- 🧩 **Subagent visibility** — active subagents with descriptions, names, and copy-to-clipboard prompts
- ⚙️ **Workflow viewer** — declared phases, the agent roster with journal-derived statuses, and the script source

**Live & real-time**

- 📡 **Server-Sent Events** — instant updates via file watching, no polling
- ⚡ **Smart polling** — skips polling when the tab is hidden, catches up on focus
- 🔔 **Desktop notifications** — browser notifications + sound chime when tasks complete
- ✏️ **Open in editor** — click file paths in the message log to open in VS Code

**Interface & platform**

- ⌨️ **Keyboard navigation** — vim-style (hjkl) + arrow keys, sidebar/board focus toggling
- 🌙 **Dark / light themes** — system preference detection, plus a 17-theme colour picker (Gruvbox, Catppuccin, Tokyo Night, Dracula, Nord, …)
- 🔌 **Auto-port discovery** — finds an available port when the default is taken
- 🔄 **Update notice** — checks NuGet for a newer version on startup and shows it in the console and the dashboard

## 📋 Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (or later, via RollForward)
- Claude Code with the **task tools enabled** — see [Task tools opt-in](#task-tools-opt-in) below

### Task tools opt-in

The Kanban board reads the task files Claude Code writes under `~/.claude/tasks/`. Those files only exist while the session has Claude Code's `TaskCreate` / `TaskGet` / `TaskUpdate` / `TaskList` tools — and per the [Claude Code tools reference](https://code.claude.com/docs/en/tools-reference), those tools are left out by default when **all three** of the following hold:

1. Claude Code is **v2.1.233 or later**, and
2. the session runs **Opus 4.8, Sonnet 5, Fable 5, Mythos 5, or a later version of those families**, and
3. **no opt-in is present**.

Those models track multi-step work without a written checklist, and the tool definitions cost context, so Claude Code omits them. On any other model — Opus 4.7, for example — the four task tools are provided by default and no opt-in is needed.

> **Symptom:** the sidebar still lists your sessions, and subagents, the message log, token/cost tracking, tool statistics and the workflow viewer all keep working (they read the session transcripts, not task files) — but the **Kanban columns and the Timeline view stay empty**, because nothing is writing task files.

To opt in, set `CLAUDE_CODE_ENABLE_TODO_TOOLS=1` for the Claude Code session. Either persistently, in `~/.claude/settings.json`:

```json
{
  "env": {
    "CLAUDE_CODE_ENABLE_TODO_TOOLS": "1"
  }
}
```

…or per launch:

```powershell
# PowerShell
$env:CLAUDE_CODE_ENABLE_TODO_TOOLS = "1"; claude
```

```bash
# bash / zsh
CLAUDE_CODE_ENABLE_TODO_TOOLS=1 claude
```

Naming any of the task tools on the command line opts a session in as well — `claude --allowedTools TaskCreate`, or including them in `claude --tools ...` alongside the other tools you use (that flag restricts built-ins to the ones you name). Background sessions and Claude Code on the web always get the task tools regardless of model.

A subagent is given the task tools only when its parent session has them, even when the subagent runs a different model — so opting the session in also restores task data for the subagent and agent-team rows on the board.

## 🚀 Getting Started

### Install

```powershell
dotnet tool install -g atc-claude-kanban
```

### Run

```powershell
# Start the dashboard (default: http://localhost:3541)
atc-claude-kanban

# Start and open browser automatically
atc-claude-kanban --open

# Custom port (fails fast if port is unavailable)
atc-claude-kanban --port 8080

# Custom Claude directory
atc-claude-kanban --dir ~/.claude-work

# Skip the NuGet update check on startup
atc-claude-kanban --no-update-check

# Print the version and exit (also -v)
atc-claude-kanban --version

# Show the options and exit (also -h)
atc-claude-kanban --help
```

Then open your browser to `http://localhost:3541` and watch your Claude Code tasks in real time.

<p align="center">
  <img src="docs/cli-started.png" alt="CLI startup banner" width="500">
</p>

> **Auto-port:** When using the default port and it's already in use, the tool automatically tries up to 10 consecutive ports (3541, 3542, ...). When `--port` is specified explicitly, the tool fails fast.
>
> The default `3541` sits outside the Windows excluded TCP range (3422–3521) to avoid collisions with dynamically reserved ports.

## ✨ Features

### 📊 Kanban Board

Three-column board showing task status with live updates:

| Column | Description |
|--------|-------------|
| **Pending** | Tasks waiting to start |
| **In Progress** | Tasks Claude is actively working on (pulsing indicator) |
| **Completed** | Finished tasks |

### 📈 Timeline View

Toggle between Kanban and Timeline views using the view toggle buttons in the header:

- Horizontal bars show each task's duration from creation to last update
- Color-coded by status: gray (pending), orange with glow (in-progress), green (completed)
- Hover tooltips show task name, status, duration, and start time
- Click any bar to open the task detail panel
- Time axis adapts to data range (seconds/minutes/hours/days)
- View preference persists across page reloads

<p align="center">
  <img src="docs/timeline-dark.png" alt="Timeline view" width="900">
</p>

### 🔔 Desktop Notifications

Click the bell icon in the header to enable browser notifications:

- Fires when a task transitions from **in_progress** to **completed**
- Includes a two-tone audio chime (synthesized via Web Audio API — no audio files)
- Click the notification to focus the window and open the completed task
- Preference saved in localStorage

### 📦 Auto-Archive

Sessions older than 7 days with no in-progress tasks are automatically archived:

- Archived sessions appear in a collapsible "Archived (N)" section at the bottom of the sidebar
- Dimmed to 50% opacity for visual distinction
- Expand/collapse state persists across page reloads
- Hidden during search or when filtering to active sessions

### 🤖 Agent Teams

When Claude Code spawns agent teams, the dashboard shows:
- Color-coded owner badges per team member
- Owner filtering dropdown
- Team info modal with member details
- Task counts per agent

<p align="center">
  <img src="docs/session-info-dark.png" alt="Team session info modal showing members and per-member task counts" width="900">
</p>

<p align="center">
  <img src="docs/team-board-dark.png" alt="Team session board with owner-coloured tasks and a subagents footer" width="900">
</p>

### 🧩 Subagents

When Claude Code spawns subagents via the Task tool, the dashboard shows:
- Active subagent count badge in the sidebar (only when subagents are running)
- Collapsible subagent panel below Kanban columns with status dots, model info, and descriptions
- Agent names and short descriptions extracted from the parent session's Agent tool_use blocks
- Foreground agent correlation via `toolUseResult` entries
- Copy button on task prompts and expandable/scrollable detail view
- "Show all" toggle to view historical subagents (default: active only)
- Parsed from JSONL transcript files at `~/.claude/projects/{hash}/{sessionId}/subagents/`
- **Workflow subagents** spawned by the Workflow tool are included too — their transcripts live one level deeper, under `subagents/workflows/{runId}/`. They carry a `⚙ workflow` badge so they're distinguishable from Agent-tool subagents at a glance, and the run id is shown in the expanded detail. A workflow agent given an output schema ends on a forced `StructuredOutput` call and never writes a text reply, so its structured result is surfaced as the agent's response instead

<p align="center">
  <img src="docs/workflow-subagents-dark.png" alt="Subagent panel listing workflow-spawned agents alongside a regular subagent" width="900">
</p>

### ⚙️ Workflow Viewer

Sessions that used the **Workflow tool** get a gear badge; click it (or press `W`) to open the workflow viewer:

- **Phase outline** — the phases declared in the script's `meta` block, with their detail lines
- **Agent roster** — every agent in the run with its task, model, tool count and duration, plus a `N/M agents done` ratio. Status comes from the run's `journal.jsonl`, the only record of whether an agent actually finished — transcript timestamps only say when it last wrote
- **Script source** — syntax-highlighted and collapsed by default, with an open-in-editor button
- A picker first when a session has several workflows
- The `meta` block is read by pattern-matching the source; the script is **never executed**

> The roster is flat: which agent ran in which phase exists only at runtime and is never written to disk.

<p align="center">
  <img src="docs/workflow-run-dark.png" alt="Workflow viewer showing the declared phases, the agent roster with journal-derived statuses, and the syntax-highlighted script source" width="900">
</p>

### 💬 Session Message Log

Toggle with the chat icon in the toolbar or `Shift+L`:

- View the conversation transcript (user prompts, assistant responses, tool calls)
- **Markdown previews** — assistant messages render real markdown (lists, code blocks, tables) in the feed, truncated on clean boundaries with a fade and a "+N lines/rows" chip
- Tool parameter badges; click any tool entry to open its **full arguments** in the detail modal (including `mcp__*` tools, with object/array args shown as formatted JSON)
- **Queued messages** — prompts queued mid-turn appear in the log with a `queued` badge (they aren't re-emitted as normal user lines, so they'd otherwise be invisible)
- **Structured command & notification detail** — slash commands, command output, and task notifications render as labelled blocks in the detail modal instead of raw `<command-name>`/`<task-notification>` XML; the list collapses a slash command to its name
- **Background task results** — a completed background agent shows its summary plus a usage chip (`· 22.3k tok · 6 tools · 119s`); click it to read the agent's full result as markdown
- **Compaction collapse** — each `/compact` shows as a single "Compacted" entry; click it to read the continuation summary as markdown in the detail modal
- **AskUserQuestion** entries show the question, the chosen answer, and each option's description
- **User image attachments** appear as chips that open a full-size preview
- Read tool calls show inline offset/limit annotations (e.g., `L45 +30`)
- Clickable file paths open in VS Code (from the message log and the tool detail modal)
- Subagent log drill-in (click agent tool calls to view subagent conversation)
- Infinite scroll with pagination for long conversations
- Resizable panel (drag the left edge)
- Open/closed state persists across page reloads (localStorage)
- Click a message to open a detail modal with a fullscreen toggle for wide tool outputs
- `ReportFindings` tool calls render as ranked cards with verdict (CONFIRMED/PLAUSIBLE) and outcome (fixed/no-change-needed/skipped) badges, file locations, and failure scenarios
- Images the agent reads via the `Read` tool surface as a chip on the tool entry; click to preview the exact image the agent saw (bytes fetched lazily)

<p align="center">
  <img src="docs/msg-log-dark.png" alt="Session log panel with tool icons, a queued prompt badge, and per-model assistant labels" width="900">
</p>

<p align="center">
  <img src="docs/msg-detail-dark.png" alt="AskUserQuestion answers rendered in the message detail modal" width="900">
</p>

<p align="center">
  <img src="docs/report-findings-dark.png" alt="ReportFindings tool call rendered as ranked findings cards with verdict and outcome badges" width="900">
</p>

<p align="center">
  <img src="docs/read-image-dark.png" alt="An image the agent read via the Read tool, previewed from the session log" width="900">
</p>

### ℹ️ Session Info

Click the info button on any session to view detailed metadata:

- Session ID, project path, git branch, and description
- Working directory (CWD) shown when it differs from the project root
- **Active goal** — the session's current `/goal` condition, shown in full (a met or cleared goal disappears)
- Plan viewer, copy path, open folder, **Tool Statistics**, and **Session Usage** actions
- **Dismiss button** — temporarily hide a session from the active list (in-memory only, restores on reload or in "All" view)

### 🎯 Activity Status

Sessions show real-time activity indicators in the sidebar:

| Status | Indicator | Condition |
|--------|-----------|-----------|
| **Thinking** | Green border | Claude is actively working (tool calls, processing) |
| **Waiting** | Amber border | An unanswered tool call sits at the JSONL tail (e.g. a permission or input prompt) |
| **Error** | Red border | Recent error in session |
| **Idle** | No indicator | No activity for 15+ seconds |

### 💰 Token & Cost Tracking

Each session shows accumulated token usage and cost:

- Token count (e.g., "45.9M tokens") and cost (e.g., "$76.19"). The cost is the figure Claude Code records for the session, which includes its subagents, when the transcript holds one; otherwise it is an estimate from list prices for the session's own transcript, shown with a `~`
- Color-coded by cost: green (<$2), yellow (<$10), orange (<$25), red (>=$25)
- Model-aware pricing from Anthropic's published list prices, covering the whole lineup — Fable and Mythos, Opus 4 through 5.5, Sonnet 4 through 5.5 and Haiku 3.5 through 5.5 — with each model's own input, cache-write, cache-read and output rate. Versions are priced apart where they differ: Opus 5.5 is $4/$20 while Opus 4.1 is $15/$75, and cache reads range from a tenth of input down to a fortieth on the newest models

### 🧮 Context Window & Usage

Each session row shows a **context-window bar** — the latest turn's prompt size (input + cache) as a percentage of the model's window. The window isn't recorded in the transcript, so it comes from the model id: 1M for current models, 200K for older ones such as Opus 4.5 and Sonnet 4.5. Claude Code compacts a conversation by itself well before a 1M window fills (on Opus 5.5, at about 367K), so once the dashboard has seen three automatic compactions on a model, the bar gets a thin **marker** where the next one is expected, learned from the latest ten. With a marker, the bar turns amber at 70% of the way to it and red past 90%; without one, the colour follows how full the window is.

The **Session Usage** modal (pie-chart icon in the session info modal) breaks token usage and estimated cost down **by participant and model** — the lead session plus each subagent, grouped under counted "Lead sessions" / "Subagents" subheaders, with **input / output / cache-read / cache-write** columns per model. Each subagent also shows its **tool-count and active duration** (`· 42 tools · 151s`) from the completion record. Workflow-spawned agents are included and marked with a `⚙ workflow` badge; since the Workflow runtime writes no completion record, their tool count and duration are derived from their own transcript. A session that switches models mid-run (e.g. Opus 4.7 → 4.8) is priced per model and shown as separate rows. Handy for spotting, e.g., Explore subagents running on Haiku while the lead runs on Opus.

> When the transcript holds Claude Code's own recorded cost, the total is that figure, and what it covers beyond the participants (title generation, compaction and other side calls) shows as an **Other calls** row. Claude Code records that figure when a run ends, so a session resumed and still working past it gets the estimate until it stops again. Otherwise the total is a list-price estimate from the per-message `usage` blocks, marked `~`, which lands about 5% under the recorded figure. Either way it is a list-price figure, not an actual charge.

<p align="center">
  <img src="docs/usage-modal-dark.png" alt="Session usage modal with per-subagent model breakdown" width="900">
</p>

<p align="center">
  <img src="docs/usage-modal-workflow-dark.png" alt="Session usage modal showing workflow-spawned agents marked with a workflow badge alongside their tool counts and durations" width="900">
</p>

### 🔧 Tool Statistics

The **Tool Statistics** modal (bar-chart icon in the session info modal) aggregates every tool call in the session into a sortable table — per-tool counts with **success / failed / rejected** outcomes and an output-impact share, plus summary chips. "Rejected" counts user-denied permission prompts (detected from the JSONL `toolUseResult`).

<p align="center">
  <img src="docs/tool-stats-dark.png" alt="Tool statistics modal" width="900">
</p>

### 🗂️ Project Grouping & Pinning

Sidebar sessions are grouped by project under collapsible headers. Each header shows an **active/total** count (e.g. `2/5`, active part in green) and a project-view button. A collapsed section **auto-expands** when newly-active work lands in it (and when you switch to the "Active Only" filter), so running sessions stay visible; idle sections stay collapsed. **Pin** any session via its pin icon to lift it into a collapsible "Pinned" group at the top. Collapsed groups and pins persist in `localStorage`.

### 🔍 Session Picker

Press `Shift+P` to filter every loaded session by **name, project folder, full path, git branch or session id**. Arrow keys move the selection, `Enter` opens, `Esc` closes. Matches are ranked by how well they fit before recency, so the first few letters of a session name usually land on it.

The picker searches all loaded sessions rather than the filtered sidebar, so it reaches a session the current project filter or the session limit would otherwise hide. Opening one expands its project section (and the "Pinned" group, if that is where it lives).

<p align="center">
  <img src="docs/session-picker-dark.png" alt="Session picker filtering sessions by project" width="900">
</p>

### 🌗 Themes

Dark and light themes follow your system preference and can be toggled with the header icon (or `T`); the choice persists across reloads.

A separate **colour theme picker** (palette icon) offers 17 popular editor palettes — Gruvbox, Catppuccin, Tokyo Night, Solarized, Dracula, Nord, Rosé Pine, Everforest, Kanagawa, One Dark, Night Owl, Monokai Pro, GitHub, Ayu, Vitesse, Synthwave '84, plus the default Ember. The colour theme is independent of light/dark (each palette has both variants) and persists across reloads.

<p align="center">
  <img src="docs/theme-picker-dark.png" alt="Colour theme picker with 17 palette swatches" width="900">
</p>

<p align="center">
  <img src="docs/UI-white.png" alt="Dashboard overview — light theme" width="900">
</p>

### ⌨️ Keyboard Shortcuts

| Key | Action |
|-----|--------|
| `?` | Show help |
| `Shift+P` | Go to session (filter by name, project, branch or id) |
| `j`/`k` | Navigate up/down |
| `h`/`l` | Navigate columns |
| `Enter` | Toggle task detail |
| `Tab` | Switch sidebar/board focus |
| `[` | Toggle sidebar |
| `T` | Toggle theme |
| `A` | Show all tasks |
| `R` | Refresh data |
| `I` | Session info |
| `P` | Open session plan |
| `C` | Copy project path |
| `F` | Open project folder |
| `D` | Delete task |
| `Ctrl+D` | Dismiss selected session |
| `Shift+C` | Copy session id |
| `Shift+L` | Toggle message log panel |
| `N` | Toggle scratchpad |
| `W` | Open the workflow viewer (sessions with workflow scripts) |

<p align="center">
  <img src="docs/help-modal-dark.png" alt="Keyboard shortcuts overlay" width="900">
</p>

### 📡 How It Works

```
Claude Code writes task JSON files
        ↓
FileSystemWatcher detects changes
        ↓
Debounce + parse + cache (IMemoryCache)
        ↓
Broadcast via Server-Sent Events
        ↓
Browser updates Kanban board in real-time
```

The tool watches these paths under `~/.claude/`:

| Path | Content |
|------|---------|
| `tasks/{sessionId}/*.json` | Individual task files |
| `teams/{teamName}/config.json` | Team configurations |
| `projects/{hash}/sessions-index.json` | Session metadata |
| `projects/{hash}/{sessionId}/subagents/agent-*.jsonl` | Subagent transcripts |
| `projects/{hash}/{sessionId}/subagents/workflows/{runId}/agent-*.jsonl` | Workflow subagent transcripts |
| `projects/{hash}/{sessionId}/subagents/workflows/{runId}/journal.jsonl` | Workflow run journal (per-agent start/result) |
| `projects/{hash}/{sessionId}/workflows/scripts/{name}-{runId}.js` | Workflow scripts |
| `plans/{slug}.md` | Plan markdown files |

## 📂 Claude Code Directory Structure

The dashboard reads from `~/.claude/`, where Claude Code stores all session data:

```
~/.claude/
├── tasks/                              ← PRIMARY: task files (what the Kanban reads)
│   ├── {sessionId}/*.json              ← Session-scoped tasks (UUID)
│   └── {teamName}/*.json               ← Team-scoped tasks (named)
│
├── teams/                              ← Team configurations (agent swarms)
│   └── {teamName}/config.json          ← Members, roles, lead agent
│
├── projects/                           ← Session metadata (enrichment)
│   └── {path-hash}/
│       ├── sessions-index.json         ← Session list with project path, git branch
│       ├── {sessionId}.jsonl           ← Session transcript (one JSON object per line)
│       ├── {sessionId}/workflows/scripts/  ← Workflow tool scripts (.js)
│       └── {sessionId}/subagents/      ← Subagent transcripts
│           └── workflows/{runId}/      ← Workflow subagent transcripts + run journal
│
└── plans/                              ← Plan markdown files
    └── {slug}.md
```

**JSON vs JSONL**: Task files, team configs, and session indexes are standard `.json` (single object). Session transcripts are `.jsonl` (JSON Lines — one JSON object per line, append-only). The dashboard only reads `.json` files; `.jsonl` transcripts are used for metadata discovery (project path, git branch).

**Session discovery**: Sessions appear on the board if they have task `.json` files under `tasks/`, or if they have active subagents under `projects/`. The `projects/` and `teams/` directories enrich sessions with metadata (project name, git branch, team members).

## ⚙️ Environment Variables

| Variable | Description |
|----------|-------------|
| `CLAUDE_CONFIG_DIR` | Path to the Claude data directory (overrides the `~/.claude` default) |
| `CLAUDE_DIR` | Fallback data directory path, used when `CLAUDE_CONFIG_DIR` is not set |
| `ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK=1` | Disable the NuGet update check on startup (`1` or `true`) |

The data directory is resolved in order: `--dir` flag > `CLAUDE_CONFIG_DIR` > `CLAUDE_DIR` > `~/.claude`. A leading `~` in either variable is expanded to your home directory.

After startup the dashboard asks nuget.org for a newer version. When there is one, the console and the dashboard show an "Update available" notice with the `dotnet tool update -g atc-claude-kanban` command; stop the dashboard before you run it, because a running tool cannot be updated. The check is skipped with `--no-update-check`, and when `ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK` or `CI` is `1` or `true`.

`CLAUDE_CODE_ENABLE_TODO_TOOLS` is **Claude Code's** variable, not the dashboard's — the dashboard never reads it. It controls whether Claude Code writes the task files this board displays; see [Task tools opt-in](#task-tools-opt-in).

## 🏗️ Architecture

- **ASP.NET Core Minimal APIs** with `Atc.Rest.MinimalApi` endpoint definitions
- **FileSystemWatcher** + `System.Threading.Channels` for event-driven file monitoring
- **Server-Sent Events** via `Results.Stream` with raw UTF-8 byte writes and `Task.Delay` heartbeats
- **Async service layer** — all file I/O uses `ReadAllTextAsync`/`WriteAllTextAsync`
- **IMemoryCache** with TTL expiration (10s sessions, 5s teams)
- **Embedded static files** — single HTML dashboard served via `ManifestEmbeddedFileProvider`
- **Smart polling** — skips activity polls when browser tab is hidden; catches up on focus
- **Selective fetching** — metadata SSE events skip task list fetching for reduced API overhead

## 🤝 How to contribute

[Contribution Guidelines](https://atc-net.github.io/introduction/about-atc#how-to-contribute)

[Coding Guidelines](https://atc-net.github.io/introduction/about-atc#coding-guidelines)
