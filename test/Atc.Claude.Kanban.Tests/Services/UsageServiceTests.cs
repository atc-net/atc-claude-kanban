namespace Atc.Claude.Kanban.Tests.Services;

/// <summary>
/// Tests for <see cref="UsageService"/>.
/// </summary>
public sealed class UsageServiceTests : IDisposable
{
    private readonly string tempDir;
    private readonly MemoryCache cache;

    public UsageServiceTests()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "atc-kanban-usage-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        cache = new MemoryCache(new MemoryCacheOptions());
    }

    public void Dispose()
    {
        cache.Dispose();

        if (Directory.Exists(tempDir))
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task GetUsage_IncludesLeadSessionAndSubagentRows()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hashU");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-u.jsonl"),
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new
                {
                    model = "claude-opus-4-6",
                    content = new[] { new { type = "text", text = "lead" } },
                    usage = new { input_tokens = 1000, output_tokens = 500, cache_creation_input_tokens = 100, cache_read_input_tokens = 2000 },
                },
            }),
            cancellationToken);

        var subagentsDir = Path.Combine(projectDir, "session-u", "subagents");
        Directory.CreateDirectory(subagentsDir);
        await File.WriteAllTextAsync(
            Path.Combine(subagentsDir, "agent-sub1.jsonl"),
            string.Join(
                "\n",
                JsonSerializer.Serialize(new { type = "user", slug = "explore", message = new { content = "go" } }),
                JsonSerializer.Serialize(new
                {
                    type = "assistant",
                    message = new
                    {
                        model = "claude-sonnet-4-6",
                        content = new[] { new { type = "text", text = "sub" } },
                        usage = new { input_tokens = 200, output_tokens = 100, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
                    },
                })),
            cancellationToken);

        var service = new UsageService(
            new SessionActivityService(tempDir, cache),
            new SubagentService(tempDir, cache));

        // Act
        var usage = await service.GetUsageAsync("session-u", cancellationToken);

        // Assert
        usage.Should().NotBeNull();
        usage!.ContextTokens.Should().Be(3100); // latest lead turn: 1000 + 2000 + 100
        usage.Rows.Should().HaveCount(2);
        usage.Rows[0].Kind.Should().Be("session");
        usage.Rows[0].Label.Should().Be("Session");
        usage.Rows[0].Model.Should().Be("claude-opus-4-6");
        usage.Rows[0].Models.Should().ContainSingle(model => model.Model == "claude-opus-4-6");

        var agentRow = usage.Rows[1];
        agentRow.Kind.Should().Be("agent");
        agentRow.Model.Should().Be("claude-sonnet-4-6");
        agentRow.TotalTokens.Should().Be(300); // 200 + 100
        agentRow.WorkflowRunId.Should().BeNull();
        usage.TotalCostUsd.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetUsage_MarksWorkflowSubagentRows_WithTheirRunId()
    {
        // Arrange — a workflow-spawned agent must be attributable in the usage breakdown,
        // not indistinguishable from an Agent-tool subagent.
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hashW");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-w.jsonl"),
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new
                {
                    model = "claude-opus-4-8",
                    content = new[] { new { type = "text", text = "lead" } },
                    usage = new { input_tokens = 900, output_tokens = 400, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
                },
            }),
            cancellationToken);

        var runDir = Path.Combine(projectDir, "session-w", "subagents", "workflows", "wf_run77");
        Directory.CreateDirectory(runDir);

        // Timestamps 45s apart plus two tool calls: a workflow agent has no Agent-tool completion
        // record, so these stats must be derived from the transcript itself.
        var agentFile = Path.Combine(runDir, "agent-wfa1.jsonl");
        await File.WriteAllTextAsync(
            agentFile,
            string.Join(
                "\n",
                JsonSerializer.Serialize(new { type = "user", slug = "verify-finding", timestamp = "2026-07-23T12:00:00.000Z", message = new { content = "verify" } }),
                JsonSerializer.Serialize(new
                {
                    type = "assistant",
                    timestamp = "2026-07-23T12:00:20.000Z",
                    message = new
                    {
                        model = "claude-sonnet-4-6",
                        content = new object[] { new { type = "tool_use", id = "t1", name = "Read", input = new { file_path = "a.cs" } } },
                        usage = new { input_tokens = 100, output_tokens = 50, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
                    },
                }),
                JsonSerializer.Serialize(new
                {
                    type = "assistant",
                    timestamp = "2026-07-23T12:00:45.000Z",
                    message = new
                    {
                        model = "claude-sonnet-4-6",
                        content = new object[] { new { type = "tool_use", id = "t2", name = "StructuredOutput", input = new { finding = "ok" } } },
                        usage = new { input_tokens = 200, output_tokens = 100, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
                    },
                })),
            cancellationToken);

        File.SetLastWriteTimeUtc(agentFile, DateTime.UtcNow.AddMinutes(-2));

        var service = new UsageService(
            new SessionActivityService(tempDir, cache),
            new SubagentService(tempDir, cache));

        // Act
        var usage = await service.GetUsageAsync("session-w", cancellationToken);

        // Assert
        usage.Should().NotBeNull();
        var agentRow = usage!.Rows.Should().ContainSingle(r => r.Kind == "agent").Subject;
        agentRow.WorkflowRunId.Should().Be("wf_run77");
        agentRow.Label.Should().Be("verify-finding");

        // Tool count and duration are derived from the transcript, not the missing Agent-tool record.
        agentRow.ToolUses.Should().Be(2);
        agentRow.DurationMs.Should().Be(45_000);
    }

    [Fact]
    public async Task GetUsage_UsesTheRecordedTotal_AndShowsTheRemainderAsOtherCalls()
    {
        // Arrange - estimates: lead $5 (1M Opus 4.6 input) + subagent $3 (1M Sonnet 4.6 input).
        // Claude Code recorded $10, which already includes the subagent.
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = await CreateSessionWithRecordedCostAsync("session-rc", CostStateLine(10.0, hasUnknownModelCost: false), cancellationToken);

        // Act
        var usage = await service.GetUsageAsync("session-rc", cancellationToken);

        // Assert
        usage.Should().NotBeNull();
        usage!.CostIsRecorded.Should().BeTrue();
        usage.TotalCostUsd.Should().BeApproximately(10.0, 1e-9);
        usage.Rows.Should().HaveCount(3);

        var otherRow = usage.Rows[2];
        otherRow.Kind.Should().Be("other");
        otherRow.Label.Should().Be(UsageService.OtherCallsLabel);
        otherRow.CostUsd.Should().BeApproximately(2.0, 1e-9);
        otherRow.TotalTokens.Should().Be(0);
        usage.Rows.Sum(row => row.CostUsd).Should().BeApproximately(usage.TotalCostUsd, 1e-9);
    }

    [Fact]
    public async Task GetUsage_KeepsTheRecordedTotal_WithoutAnOtherRow_WhenItIsBelowTheEstimates()
    {
        // Arrange - recorded $7 against $8 of estimates
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = await CreateSessionWithRecordedCostAsync("session-rl", CostStateLine(7.0, hasUnknownModelCost: false), cancellationToken);

        // Act
        var usage = await service.GetUsageAsync("session-rl", cancellationToken);

        // Assert
        usage.Should().NotBeNull();
        usage!.CostIsRecorded.Should().BeTrue();
        usage.TotalCostUsd.Should().BeApproximately(7.0, 1e-9);
        usage.Rows.Should().NotContain(row => row.Kind == "other");
    }

    [Fact]
    public async Task GetUsage_FallsBackToTheEstimates_WhenTheRecordedCostLeavesAModelOut()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = await CreateSessionWithRecordedCostAsync("session-ru", CostStateLine(10.0, hasUnknownModelCost: true), cancellationToken);

        // Act
        var usage = await service.GetUsageAsync("session-ru", cancellationToken);

        // Assert - the sum of the participants: $5 + $3
        usage.Should().NotBeNull();
        usage!.CostIsRecorded.Should().BeFalse();
        usage.TotalCostUsd.Should().BeApproximately(8.0, 1e-9);
        usage.Rows.Should().HaveCount(2);
    }

    private static string CostStateLine(
        double totalCostUsd,
        bool hasUnknownModelCost)
        => JsonSerializer.Serialize(new
        {
            type = "cost-state",
            sessionId = "synthetic",
            totalCostUSD = totalCostUsd,
            startTime = 0L,
            modelUsage = new { },
            hasUnknownModelCost,
        });

    private async Task<UsageService> CreateSessionWithRecordedCostAsync(
        string sessionId,
        string costStateLine,
        CancellationToken cancellationToken)
    {
        var projectDir = Path.Combine(tempDir, "projects", "hash-" + sessionId);
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, sessionId + ".jsonl"),
            string.Join(
                "\n",
                JsonSerializer.Serialize(new
                {
                    type = "assistant",
                    message = new
                    {
                        model = "claude-opus-4-6",
                        content = new[] { new { type = "text", text = "lead" } },
                        usage = new { input_tokens = 1_000_000, output_tokens = 0, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
                    },
                }),
                costStateLine),
            cancellationToken);

        var subagentsDir = Path.Combine(projectDir, sessionId, "subagents");
        Directory.CreateDirectory(subagentsDir);
        await File.WriteAllTextAsync(
            Path.Combine(subagentsDir, "agent-rc1.jsonl"),
            string.Join(
                "\n",
                JsonSerializer.Serialize(new { type = "user", slug = "explore", message = new { content = "go" } }),
                JsonSerializer.Serialize(new
                {
                    type = "assistant",
                    message = new
                    {
                        model = "claude-sonnet-4-6",
                        content = new[] { new { type = "text", text = "sub" } },
                        usage = new { input_tokens = 1_000_000, output_tokens = 0, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
                    },
                })),
            cancellationToken);

        return new UsageService(
            new SessionActivityService(tempDir, cache),
            new SubagentService(tempDir, cache));
    }
}