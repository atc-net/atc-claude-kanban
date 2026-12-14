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