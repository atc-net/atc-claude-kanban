namespace Atc.Claude.Kanban.Tests.Services;

/// <summary>
/// Tests for <see cref="CompactPointTracker"/>.
/// </summary>
public sealed class CompactPointTrackerTests
{
    private const string Opus = "claude-opus-5-5";

    private static readonly DateTimeOffset Start = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GetCompactPoint_IsNull_WithFewerThanThreeCompactions()
    {
        // Arrange
        var tracker = new CompactPointTracker();
        tracker.Record([Sample("a", 0, 360_000), Sample("b", 1, 370_000)]);

        // Act & Assert
        tracker.GetCompactPoint(Opus).Should().BeNull();
    }

    [Fact]
    public void GetCompactPoint_IsTheMedian_OnceThreeAreSeen()
    {
        // Arrange
        var tracker = new CompactPointTracker();
        tracker.Record([Sample("a", 0, 380_000), Sample("b", 1, 202_000), Sample("c", 2, 367_000)]);

        // Act & Assert
        tracker.GetCompactPoint(Opus).Should().Be(367_000);
    }

    [Fact]
    public void GetCompactPoint_AveragesTheMiddleTwo_ForAnEvenCount()
    {
        // Arrange
        var tracker = new CompactPointTracker();
        tracker.Record([Sample("a", 0, 360_000), Sample("b", 1, 370_000), Sample("c", 2, 380_000), Sample("d", 3, 390_000)]);

        // Act & Assert
        tracker.GetCompactPoint(Opus).Should().Be(375_000);
    }

    [Fact]
    public void GetCompactPoint_UsesOnlyTheLatestTen()
    {
        // Arrange - five old compactions at a much higher point, then ten recent ones
        var tracker = new CompactPointTracker();
        var samples = new List<CompactionSample>();

        for (var i = 0; i < 5; i++)
        {
            samples.Add(Sample($"old-{i}", i, 900_000));
        }

        for (var i = 0; i < 10; i++)
        {
            samples.Add(Sample($"new-{i}", 100 + i, 367_000));
        }

        tracker.Record(samples);

        // Act & Assert
        tracker.GetCompactPoint(Opus).Should().Be(367_000);
    }

    [Fact]
    public void Record_IgnoresACompactionAlreadySeen()
    {
        // Arrange - a rescan, and a successor transcript repeating its parent's entry, both
        // record the same compaction again
        var tracker = new CompactPointTracker();
        var repeated = Sample("same", 0, 900_000);
        tracker.Record([repeated, Sample("b", 1, 360_000), Sample("c", 2, 370_000)]);
        tracker.Record([repeated]);
        tracker.Record([repeated with { Timestamp = Start.AddHours(5) }]);

        // Act & Assert - counted once, the median of three is 370K, not of five
        tracker.GetCompactPoint(Opus).Should().Be(370_000);
    }

    [Fact]
    public void GetCompactPoint_KeepsModelsApart()
    {
        // Arrange
        var tracker = new CompactPointTracker();
        tracker.Record([Sample("a", 0, 367_000), Sample("b", 1, 367_000), Sample("c", 2, 367_000)]);

        // Act & Assert
        tracker.GetCompactPoint("claude-fable-5-2").Should().BeNull();
        tracker.GetCompactPoint(null).Should().BeNull();
    }

    private static CompactionSample Sample(
        string key,
        int hour,
        long preTokens)
        => new(key, Opus, Start.AddHours(hour), preTokens);
}