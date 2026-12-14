namespace Atc.Claude.Kanban.Tests.Services;

/// <summary>
/// Tests for <see cref="SessionActivityService"/>.
/// </summary>
public sealed class SessionActivityServiceTests : IDisposable
{
    private const string ToolResultEntry =
        """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t1"}]}}""";

    private readonly string tempDir;
    private readonly MemoryCache cache;

    public SessionActivityServiceTests()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "atc-kanban-activity-test-" + Guid.NewGuid().ToString("N"));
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
    public void DeriveStatus_ReturnsIdle_WhenElapsedOver60s()
    {
        var tail = JsonSerializer.Serialize(new { type = "assistant", message = new { content = new[] { new { type = "text", text = "done" } } } });
        var status = SessionActivityService.DeriveStatusFromEntries(tail, 61);
        status.Should().Be("idle");
    }

    [Fact]
    public void DeriveStatus_ReturnsThinking_WhenAssistantToolUseWithin15s()
    {
        var tail = JsonSerializer.Serialize(new
        {
            type = "assistant",
            message = new
            {
                content = new[] { new { type = "tool_use", id = "t1", name = "Read" } },
            },
        });

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 5);
        status.Should().Be("thinking");
    }

    [Fact]
    public void DeriveStatus_ReturnsWaiting_WhenAssistantTextWithin15s()
    {
        var tail = JsonSerializer.Serialize(new
        {
            type = "assistant",
            message = new
            {
                content = new[] { new { type = "text", text = "Here is my response." } },
            },
        });

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 5);
        status.Should().Be("waiting");
    }

    [Fact]
    public void DeriveStatus_ReturnsThinking_WhenProgressIsLastEntry()
    {
        // Progress is the most recent entry — within 15s = thinking
        var tail = string.Join(
            "\n",
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new { content = new[] { new { type = "tool_use", id = "t1", name = "Bash" } } },
            }),
            JsonSerializer.Serialize(new { type = "progress", data = new { type = "hook_progress" } }));

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 5);
        status.Should().Be("thinking");
    }

    [Fact]
    public void DeriveStatus_ReturnsThinking_WhenUserEntryWithin15s()
    {
        var tail = JsonSerializer.Serialize(new { type = "user", message = new { content = "my question" } });
        var status = SessionActivityService.DeriveStatusFromEntries(tail, 2);
        status.Should().Be("thinking");
    }

    [Fact]
    public void DeriveStatus_ReturnsError_WhenErrorEntryPresent()
    {
        var tail = string.Join(
            "\n",
            JsonSerializer.Serialize(new { type = "assistant", message = new { content = new[] { new { type = "text", text = "ok" } } } }),
            JsonSerializer.Serialize(new { type = "error", message = "something broke" }));

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 5);
        status.Should().Be("error");
    }

    [Fact]
    public void DeriveStatus_ReturnsWaiting_WhenToolUsePendingOver15s()
    {
        // Timestamp must be >15s ago for waiting detection (uses entry timestamp, not file mtime)
        var oldTimestamp = DateTime.UtcNow.AddSeconds(-30).ToString("O");
        var tail = JsonSerializer.Serialize(new
        {
            type = "assistant",
            timestamp = oldTimestamp,
            message = new
            {
                content = new[] { new { type = "tool_use", id = "t1", name = "Bash" } },
            },
        });

        // 25s elapsed (file mtime) + 30s old timestamp — waiting for permission
        SessionActivityService.DeriveStatusFromEntries(tail, 25).Should().Be("waiting");

        // 120s elapsed — still waiting, not idle (permission prompt doesn't expire)
        SessionActivityService.DeriveStatusFromEntries(tail, 120).Should().Be("waiting");
    }

    [Fact]
    public void DeriveStatus_ReturnsIdle_WhenTextResponseBetween15And60s()
    {
        var tail = JsonSerializer.Serialize(new
        {
            type = "assistant",
            message = new
            {
                content = new[] { new { type = "text", text = "done" } },
            },
        });

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 30);
        status.Should().Be("idle");
    }

    [Fact]
    public void DeriveStatus_ReturnsIdle_WhenEmptyTail()
    {
        var status = SessionActivityService.DeriveStatusFromEntries(string.Empty, 5);
        status.Should().Be("idle");
    }

    [Fact]
    public async Task GetActivityStatus_ReturnsIdle_WhenNoJsonlFile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = new SessionActivityService(tempDir, cache);

        var status = await service.GetActivityStatusAsync("nonexistent", cancellationToken);
        status.Should().Be("idle");
    }

    [Fact]
    public async Task GetTokenUsage_ReturnsNull_WhenNoJsonlFile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = new SessionActivityService(tempDir, cache);

        var usage = await service.GetTokenUsageAsync("nonexistent", cancellationToken);
        usage.Should().BeNull();
    }

    [Fact]
    public async Task GetTokenUsage_AccumulatesTokensFromUsageBlocks()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-tok");
        Directory.CreateDirectory(projectDir);

        var jsonl = string.Join(
            "\n",
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new
                {
                    model = "claude-opus-4-6",
                    content = new[] { new { type = "text", text = "first" } },
                    usage = new
                    {
                        input_tokens = 100,
                        output_tokens = 50,
                        cache_creation_input_tokens = 10,
                        cache_read_input_tokens = 200,
                    },
                },
            }),
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new
                {
                    model = "claude-opus-4-6",
                    content = new[] { new { type = "text", text = "second" } },
                    usage = new
                    {
                        input_tokens = 150,
                        output_tokens = 75,
                        cache_creation_input_tokens = 20,
                        cache_read_input_tokens = 300,
                    },
                },
            }));

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-tok.jsonl"),
            jsonl,
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        var usage = await service.GetTokenUsageAsync("session-tok", cancellationToken);

        usage.Should().NotBeNull();
        usage!.InputTokens.Should().Be(250);
        usage.OutputTokens.Should().Be(125);
        usage.CacheCreationTokens.Should().Be(30);
        usage.CacheReadTokens.Should().Be(500);
        usage.Model.Should().Be("claude-opus-4-6");
        usage.CostUsd.Should().BeGreaterThan(0);

        // Context size reflects the latest turn only (input + cache read + cache creation),
        // not the cumulative totals: 150 + 300 + 20 = 470.
        usage.ContextTokens.Should().Be(470);
    }

    [Fact]
    public async Task GetTokenUsage_CountsRepeatedMessageIdOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-dedup");
        Directory.CreateDirectory(projectDir);

        // A multi-block assistant turn is written as several JSONL lines that all repeat
        // the same message.id and the same usage object. Only one must be counted.
        var duplicatedLine = JsonSerializer.Serialize(new
        {
            type = "assistant",
            message = new
            {
                id = "msg_dup_1",
                model = "claude-opus-4-6",
                content = new[] { new { type = "text", text = "x" } },
                usage = new
                {
                    input_tokens = 100,
                    output_tokens = 50,
                    cache_creation_input_tokens = 10,
                    cache_read_input_tokens = 200,
                },
            },
        });

        var jsonl = string.Join("\n", duplicatedLine, duplicatedLine, duplicatedLine);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-dedup.jsonl"),
            jsonl,
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        var usage = await service.GetTokenUsageAsync("session-dedup", cancellationToken);

        usage.Should().NotBeNull();
        usage!.InputTokens.Should().Be(100);
        usage.OutputTokens.Should().Be(50);
        usage.CacheCreationTokens.Should().Be(10);
        usage.CacheReadTokens.Should().Be(200);
    }

    [Fact]
    public async Task GetTokenUsage_SplitsUsageAndCostByModel()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-multi");
        Directory.CreateDirectory(projectDir);

        var jsonl = string.Join(
            "\n",
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new
                {
                    id = "msg_opus",
                    model = "claude-opus-4-8",
                    content = new[] { new { type = "text", text = "lead" } },
                    usage = new { input_tokens = 1000, output_tokens = 500, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
                },
            }),
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new
                {
                    id = "msg_haiku",
                    model = "claude-haiku-4-5",
                    content = new[] { new { type = "text", text = "bg" } },
                    usage = new { input_tokens = 10, output_tokens = 5, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
                },
            }));

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-multi.jsonl"),
            jsonl,
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        var usage = await service.GetTokenUsageAsync("session-multi", cancellationToken);

        usage.Should().NotBeNull();
        usage!.Models.Should().HaveCount(2);

        // Dominant model (most tokens) drives the headline label.
        usage.Model.Should().Be("claude-opus-4-8");
        usage.Models[0].Model.Should().Be("claude-opus-4-8");

        var haiku = usage.Models.Single(model => model.Model == "claude-haiku-4-5");
        haiku.TotalTokens.Should().Be(15);

        // Each model is priced with its own rate, so the total equals the sum of the parts.
        var opus = usage.Models.Single(model => model.Model == "claude-opus-4-8");
        (opus.CostUsd + haiku.CostUsd).Should().BeApproximately(usage.CostUsd, 1e-9);
    }

    [Fact]
    public async Task GetTokenUsage_TakesTheRecordedCostFromTheLastCostStateEntry()
    {
        // Arrange - Claude Code rewrites cost-state as the session runs; the last one wins
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-cost-state");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-cs.jsonl"),
            string.Join(
                "\n",
                JsonSerializer.Serialize(new { type = "cost-state", totalCostUSD = 1.25, hasUnknownModelCost = false }),
                JsonSerializer.Serialize(new
                {
                    type = "assistant",
                    message = new { id = "msg_cs", model = "claude-opus-4-8", content = new[] { new { type = "text", text = "ok" } }, usage = new { input_tokens = 10, output_tokens = 5 } },
                }),
                JsonSerializer.Serialize(new { type = "cost-state", totalCostUSD = 3.5, hasUnknownModelCost = false })),
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        // Act
        var usage = await service.GetTokenUsageAsync("session-cs", cancellationToken);

        // Assert - the estimate is still computed from the transcript alone
        usage.Should().NotBeNull();
        usage!.RecordedCostUsd.Should().Be(3.5);
        usage.TotalTokens.Should().Be(15);
    }

    [Fact]
    public async Task GetTokenUsage_HasNoRecordedCost_WhenABilledTurnFollowsTheLastCostState()
    {
        // Arrange - a resumed session keeps working after the cost-state its last run wrote,
        // so that total no longer covers the session; a turn with no tokens changes nothing
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-stale-cost-state");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-stale.jsonl"),
            string.Join(
                "\n",
                AssistantLine("msg_before", "claude-opus-5-5", 1_000),
                JsonSerializer.Serialize(new { type = "cost-state", totalCostUSD = 1.25, hasUnknownModelCost = false }),
                AssistantLine("msg_empty", "<synthetic>", 0)),
            cancellationToken);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-resumed.jsonl"),
            string.Join(
                "\n",
                AssistantLine("msg_before", "claude-opus-5-5", 1_000),
                JsonSerializer.Serialize(new { type = "cost-state", totalCostUSD = 1.25, hasUnknownModelCost = false }),
                AssistantLine("msg_after", "claude-opus-5-5", 2_000)),
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        // Act
        var unchanged = await service.GetTokenUsageAsync("session-stale", cancellationToken);
        var resumed = await service.GetTokenUsageAsync("session-resumed", cancellationToken);

        // Assert
        unchanged!.RecordedCostUsd.Should().Be(1.25);
        resumed!.RecordedCostUsd.Should().BeNull();
        resumed.CostUsd.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetTokenUsage_HasNoRecordedCost_WhenTheTranscriptHasNoCostState()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-no-cost-state");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-ncs.jsonl"),
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new { id = "msg_ncs", model = "claude-opus-4-8", content = new[] { new { type = "text", text = "ok" } }, usage = new { input_tokens = 10, output_tokens = 5 } },
            }),
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        // Act
        var usage = await service.GetTokenUsageAsync("session-ncs", cancellationToken);

        // Assert
        usage.Should().NotBeNull();
        usage!.RecordedCostUsd.Should().BeNull();
        usage.CostUsd.Should().BeGreaterThan(0);
    }

    [Theory]
    [InlineData("{\"type\":\"cost-state\",\"totalCostUSD\":2.5,\"hasUnknownModelCost\":false}", 2.5)]
    [InlineData("{\"type\":\"cost-state\",\"totalCostUSD\":2.5}", 2.5)]
    [InlineData("{\"type\":\"cost-state\",\"totalCostUSD\":2.5,\"hasUnknownModelCost\":true}", null)]
    [InlineData("{\"type\":\"cost-state\",\"hasUnknownModelCost\":false}", null)]
    [InlineData("{\"type\":\"cost-state\",\"totalCostUSD\":\"2.5\"}", null)]
    [InlineData("{\"type\":\"cost-state\",\"totalCostUSD\":-1}", null)]
    [InlineData("{\"type\":\"cost-state\",\"totalCost", null)]
    [InlineData(null, null)]
    public void ReadRecordedCost_ReturnsTheTotal_OnlyWhenItIsComplete(
        string? costStateLine,
        double? expected)
        => SessionActivityService.ReadRecordedCost(costStateLine).Should().Be(expected);

    [Fact]
    public async Task GetTokenUsage_TakesTheWindowFromTheLatestTurnsModel()
    {
        // Arrange - the session moved from Haiku 4.5 to Opus 4.5 (both 200K), then a
        // "<synthetic>" reply with an empty usage block, which is no turn of its own
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-window");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-win.jsonl"),
            string.Join(
                "\n",
                AssistantLine("msg_w1", "claude-haiku-4-5-20251001", 50_000),
                AssistantLine("msg_w2", "claude-opus-4-5-20251101", 80_000),
                AssistantLine("msg_w3", "<synthetic>", 0)),
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        // Act
        var usage = await service.GetTokenUsageAsync("session-win", cancellationToken);

        // Assert
        usage.Should().NotBeNull();
        usage!.ContextModel.Should().Be("claude-opus-4-5-20251101");
        usage.ContextTokens.Should().Be(80_000);
        usage.ContextWindowTokens.Should().Be(200_000);
    }

    [Fact]
    public async Task GetTokenUsage_Uses1M_ForACurrentModel()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-window-1m");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-1m.jsonl"),
            AssistantLine("msg_1m", "claude-opus-5-5", 120_000),
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        // Act
        var usage = await service.GetTokenUsageAsync("session-1m", cancellationToken);

        // Assert
        usage!.ContextWindowTokens.Should().Be(1_000_000);
        usage.CompactAtTokens.Should().BeNull();
    }

    [Fact]
    public async Task GetTokenUsage_LearnsTheCompactPointFromAutomaticCompactions()
    {
        // Arrange - three automatic compactions on Opus 5.5, a manual one (ignored), and one at
        // the head of the transcript before any turn (its model is unknown, so ignored)
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-compact");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-cmp.jsonl"),
            string.Join(
                "\n",
                BoundaryLine("u-head", "auto", 999_000, "2026-12-01T09:00:00Z"),
                AssistantLine("msg_c1", "claude-opus-5-5", 300_000),
                BoundaryLine("u-1", "auto", 360_000, "2026-12-01T10:00:00Z"),
                BoundaryLine("u-2", "manual", 100_000, "2026-12-01T11:00:00Z"),
                BoundaryLine("u-3", "auto", 380_000, "2026-12-01T12:00:00Z"),
                BoundaryLine("u-4", "auto", 370_000, "2026-12-01T13:00:00Z"),
                AssistantLine("msg_c2", "claude-opus-5-5", 60_000)),
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        // Act - read twice; the second read comes from the cache and must not count them again
        var first = await service.GetTokenUsageAsync("session-cmp", cancellationToken);
        var second = await service.GetTokenUsageAsync("session-cmp", cancellationToken);

        // Assert
        first!.CompactAtTokens.Should().Be(370_000);
        second!.CompactAtTokens.Should().Be(370_000);
        second.ContextTokens.Should().Be(60_000);
        second.TotalTokens.Should().Be(360_000);
    }

    [Fact]
    public void TryReadCompaction_ReadsAnAutomaticCompaction()
    {
        // Arrange
        var compactions = new List<CompactionSample>();

        // Act
        var isBoundary = SessionActivityService.TryReadCompaction(
            BoundaryLine("u-auto", "auto", 367_000, "2026-12-01T10:00:00Z"),
            "claude-opus-5-5",
            compactions);

        // Assert
        isBoundary.Should().BeTrue();
        compactions.Should().ContainSingle();
        compactions[0].Key.Should().Be("u-auto");
        compactions[0].Model.Should().Be("claude-opus-5-5");
        compactions[0].PreTokens.Should().Be(367_000);
        compactions[0].Timestamp.Should().Be(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void TryReadCompaction_KeysOnTimeAndSize_WithoutAUuid()
    {
        // Arrange
        var compactions = new List<CompactionSample>();
        var line = JsonSerializer.Serialize(new
        {
            type = "system",
            subtype = "compact_boundary",
            timestamp = "2026-12-01T10:00:00Z",
            compactMetadata = new { trigger = "auto", preTokens = 367_000 },
        });

        // Act
        SessionActivityService.TryReadCompaction(line, "claude-opus-5-5", compactions);

        // Assert
        compactions.Should().ContainSingle();
        compactions[0].Key.Should().Be("2026-12-01T10:00:00.0000000+00:00|367000");
    }

    [Fact]
    public void TryReadCompaction_SkipsManualCompactions_AndLinesThatAreNotOne()
    {
        // Arrange
        var compactions = new List<CompactionSample>();
        var other = JsonSerializer.Serialize(new { type = "system", subtype = "something_else" });

        // Act
        var isManualBoundary = SessionActivityService.TryReadCompaction(
            BoundaryLine("u-manual", "manual", 100_000, "2026-12-01T10:00:00Z"),
            "claude-opus-5-5",
            compactions);
        var isOtherBoundary = SessionActivityService.TryReadCompaction(other, "claude-opus-5-5", compactions);

        // Assert
        isManualBoundary.Should().BeTrue();
        isOtherBoundary.Should().BeFalse();
        compactions.Should().BeEmpty();
    }

    [Fact]
    public async Task HasTaskCreateAfter_ScansAgain_WhenTheTranscriptWasTrimmed()
    {
        // Arrange - a first scan finds no create and leaves a floor at the transcript's end.
        // Claude Code then trims the transcript in place to below that floor and appends a
        // TaskCreate: it lies under the old floor, so only a fresh scan can find it.
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-trim");
        Directory.CreateDirectory(projectDir);
        var transcriptPath = Path.Combine(projectDir, "session-trim.jsonl");
        var afterUtc = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        var longTranscript = string.Join("\n", Enumerable.Range(1, 50).Select(minute => TextLine(afterUtc.AddMinutes(minute)))) + "\n";
        await File.WriteAllTextAsync(transcriptPath, longTranscript, cancellationToken);

        var service = new SessionActivityService(tempDir, cache);
        var beforeTrim = await service.HasTaskCreateAfterAsync("session-trim", afterUtc, cancellationToken);

        var trimmedTranscript = string.Join(
            "\n",
            TextLine(afterUtc.AddMinutes(60)),
            TaskCreateUseLine(afterUtc.AddMinutes(61)),
            TaskCreateResultLine(afterUtc.AddMinutes(61).AddSeconds(1)),
            TextLine(afterUtc.AddMinutes(62))) + "\n";
        await File.WriteAllTextAsync(transcriptPath, trimmedTranscript, cancellationToken);

        // Act
        var afterTrim = await service.HasTaskCreateAfterAsync("session-trim", afterUtc, cancellationToken);

        // Assert
        trimmedTranscript.Length.Should().BeLessThan(longTranscript.Length);
        beforeTrim.Should().BeFalse();
        afterTrim.Should().BeTrue();
    }

    private static string TextLine(DateTime timestampUtc)
        => JsonSerializer.Serialize(new
        {
            type = "assistant",
            timestamp = timestampUtc.ToString("O", CultureInfo.InvariantCulture),
            message = new { role = "assistant", content = new[] { new { type = "text", text = "Working on it." } } },
        });

    private static string TaskCreateUseLine(DateTime timestampUtc)
        => JsonSerializer.Serialize(new
        {
            type = "assistant",
            timestamp = timestampUtc.ToString("O", CultureInfo.InvariantCulture),
            message = new
            {
                role = "assistant",
                content = new object[] { new { type = "tool_use", id = "toolu_create", name = "TaskCreate", input = new { subject = "Next" } } },
            },
        });

    private static string TaskCreateResultLine(DateTime timestampUtc)
        => JsonSerializer.Serialize(new
        {
            type = "user",
            timestamp = timestampUtc.ToString("O", CultureInfo.InvariantCulture),
            message = new { role = "user", content = new object[] { new { type = "tool_result", tool_use_id = "toolu_create", content = "Task #3 created successfully: Next" } } },
            toolUseResult = new { task = new { id = "3", subject = "Next" } },
        });

    private static string AssistantLine(
        string messageId,
        string model,
        long cacheReadTokens)
        => JsonSerializer.Serialize(new
        {
            type = "assistant",
            message = new
            {
                id = messageId,
                model,
                content = new[] { new { type = "text", text = "ok" } },
                usage = new { input_tokens = 0, output_tokens = 0, cache_read_input_tokens = cacheReadTokens },
            },
        });

    private static string BoundaryLine(
        string uuid,
        string trigger,
        long preTokens,
        string timestamp)
        => JsonSerializer.Serialize(new
        {
            type = "system",
            subtype = "compact_boundary",
            uuid,
            timestamp,
            compactMetadata = new { trigger, preTokens },
        });

    [Fact]
    public async Task GetTokenUsage_LeavesOutAModelWithNoTokens()
    {
        // Arrange - Claude Code writes some replies under the model "<synthetic>" with an
        // all-zero usage block; it must not add an empty row to the per-model breakdown
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-synthetic");
        Directory.CreateDirectory(projectDir);

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-syn.jsonl"),
            string.Join(
                "\n",
                JsonSerializer.Serialize(new
                {
                    type = "assistant",
                    message = new { id = "msg_syn", model = "<synthetic>", content = new[] { new { type = "text", text = "No response requested." } }, usage = new { input_tokens = 0, output_tokens = 0, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 } },
                }),
                JsonSerializer.Serialize(new
                {
                    type = "assistant",
                    message = new { id = "msg_real", model = "claude-opus-4-8", content = new[] { new { type = "text", text = "ok" } }, usage = new { input_tokens = 10, output_tokens = 5 } },
                })),
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        // Act
        var usage = await service.GetTokenUsageAsync("session-syn", cancellationToken);

        // Assert
        usage.Should().NotBeNull();
        usage!.Models.Should().ContainSingle().Which.Model.Should().Be("claude-opus-4-8");
        usage.Model.Should().Be("claude-opus-4-8");
    }

    [Theory]
    [InlineData(1_000_000L, 10.00)]
    [InlineData(400_000L, 7.75)]
    [InlineData(null, 6.25)]
    public async Task GetTokenUsage_PricesOneHourCacheWritesFromTheNestedSplit(
        long? oneHourTokens,
        double expectedCost)
    {
        // Arrange - one Opus 4.8 turn writing a million cache tokens ($6.25 five-minute,
        // $10 one-hour). A split that covers only part of the flat figure leaves the rest
        // at the five-minute price, and a block with no split is all five-minute.
        var cancellationToken = TestContext.Current.CancellationToken;
        var projectDir = Path.Combine(tempDir, "projects", "hash-cache-ttl");
        Directory.CreateDirectory(projectDir);

        var usageBlock = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["input_tokens"] = 0,
            ["output_tokens"] = 0,
            ["cache_read_input_tokens"] = 0,
            ["cache_creation_input_tokens"] = 1_000_000,
        };

        if (oneHourTokens is not null)
        {
            usageBlock["cache_creation"] = new { ephemeral_5m_input_tokens = 0, ephemeral_1h_input_tokens = oneHourTokens.Value };
        }

        await File.WriteAllTextAsync(
            Path.Combine(projectDir, "session-ttl.jsonl"),
            JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new { id = "msg_ttl", model = "claude-opus-4-8", content = new[] { new { type = "text", text = "ok" } }, usage = usageBlock },
            }),
            cancellationToken);

        var service = new SessionActivityService(tempDir, cache);

        // Act
        var usage = await service.GetTokenUsageAsync("session-ttl", cancellationToken);

        // Assert - the displayed cache-write total stays the flat figure
        usage.Should().NotBeNull();
        usage!.CostUsd.Should().BeApproximately(expectedCost, 1e-9);
        usage.CacheCreationTokens.Should().Be(1_000_000);
    }

    [Fact]
    public void DeriveStatus_ReturnsThinking_WhenToolResultIsBuriedUnderSidecarEntries()
    {
        // A tool result is the signal that work is in flight, even though Claude Code
        // appends several bookkeeping entries after it.
        var tail = WithSidecars(ToolResultEntry);

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 0);

        status.Should().Be("thinking");
    }

    [Fact]
    public void DeriveStatus_ReturnsThinking_WhenInFlightTurnPausesBetween15And60s()
    {
        // A model turn routinely pauses longer than the thinking threshold between
        // transcript writes; that is still work in flight, not an idle session.
        var tail = WithSidecars(ToolResultEntry);

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 30);

        status.Should().Be("thinking");
    }

    [Fact]
    public void DeriveStatus_ReturnsIdle_WhenInFlightTurnExceedsIdleThreshold()
    {
        var tail = WithSidecars(ToolResultEntry);

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 61);

        status.Should().Be("idle");
    }

    [Fact]
    public void DeriveStatus_ReturnsThinking_WhenAssistantToolUseIsBuriedUnderSidecarEntries()
    {
        var tail = WithSidecars(JsonSerializer.Serialize(new
        {
            type = "assistant",
            message = new { content = new[] { new { type = "tool_use", id = "t1", name = "Bash" } } },
        }));

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 5);

        status.Should().Be("thinking");
    }

    [Fact]
    public void DeriveStatus_ReturnsWaiting_WhenAssistantTextIsBuriedUnderSidecarEntries()
    {
        var tail = WithSidecars(JsonSerializer.Serialize(new
        {
            type = "assistant",
            message = new { content = new[] { new { type = "text", text = "done" } } },
        }));

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 5);

        status.Should().Be("waiting");
    }

    [Fact]
    public void DeriveStatus_ReturnsError_WhenErrorEntryIsBuriedUnderSidecarEntries()
    {
        var tail = WithSidecars(string.Join(
            Environment.NewLine,
            ToolResultEntry,
            JsonSerializer.Serialize(new { type = "error", message = "something broke" })));

        var status = SessionActivityService.DeriveStatusFromEntries(tail, 5);

        status.Should().Be("error");
    }

    [Theory]
    [InlineData("idle", "busy", "thinking")]
    [InlineData("thinking", "busy", "thinking")]
    [InlineData("waiting", "busy", "thinking")]
    [InlineData("error", "busy", "error")]
    [InlineData("thinking", "waiting", "waiting")]
    [InlineData("idle", "waiting", "waiting")]
    [InlineData("error", "waiting", "error")]
    [InlineData("thinking", "idle", "idle")]
    [InlineData("waiting", "idle", "waiting")]
    [InlineData("error", "idle", "error")]
    [InlineData("idle", "idle", "idle")]
    [InlineData("thinking", null, "thinking")]
    [InlineData("idle", "something-new", "idle")]
    public void ApplyRegistryStatus_CombinesTranscriptAndRegistry(
        string transcriptStatus,
        string? registryStatus,
        string expected)
        => SessionActivityService.ApplyRegistryStatus(transcriptStatus, registryStatus).Should().Be(expected);

    [Fact]
    public async Task GetActivityStatus_ReturnsThinking_WhenLargeBookkeepingLinesFollowTheConversation()
    {
        // Arrange - Claude Code writes whole API request bodies after the conversation, so the
        // newest conversation entry can lie far beyond the first tail window
        var cancellationToken = TestContext.Current.CancellationToken;
        const string sessionId = "session-buried";
        var projectDir = Path.Combine(tempDir, "projects", "p");
        Directory.CreateDirectory(projectDir);

        var jsonl = string.Join(
            "\n",
            [
                JsonSerializer.Serialize(new
                {
                    parentUuid = (string?)null,
                    type = "user",
                    message = new { content = new[] { new { type = "tool_result", tool_use_id = "t1" } } },
                }),
                JsonSerializer.Serialize(new { type = "api-request-blob", hash = "h", message = new string('x', 300_000) }),
                JsonSerializer.Serialize(new { type = "api-request-shape", shape = new string('y', 80_000) }),
                .. SidecarEntries,
            ]);

        await File.WriteAllTextAsync(Path.Combine(projectDir, $"{sessionId}.jsonl"), jsonl, cancellationToken);
        var service = new SessionActivityService(tempDir, cache);

        // Act
        var status = await service.GetActivityStatusAsync(sessionId, cancellationToken);

        // Assert
        status.Should().Be("thinking");
    }

    // Claude Code appends bookkeeping entries after a turn. They carry no status signal,
    // so a real conversation entry is almost never the last line of a live transcript.
    private static readonly string[] SidecarEntries =
    [
        """{"type":"attachment"}""",
        """{"type":"last-prompt"}""",
        """{"type":"ai-title"}""",
        """{"type":"mode"}""",
        """{"type":"permission-mode"}""",
        """{"type":"atis-latch"}""",
        """{"type":"attachment"}""",
    ];

    private static string WithSidecars(string conversationEntries)
        => string.Join(Environment.NewLine, [conversationEntries, .. SidecarEntries]);
}