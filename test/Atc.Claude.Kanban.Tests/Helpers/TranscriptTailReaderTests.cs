namespace Atc.Claude.Kanban.Tests.Helpers;

/// <summary>
/// Tests for <see cref="TranscriptTailReader"/>.
/// </summary>
public sealed class TranscriptTailReaderTests : IDisposable
{
    private readonly string tempDir;

    public TranscriptTailReaderTests()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "atc-kanban-tail-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(tempDir))
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("""{"type":"api-request-blob","hash":"h"}""")]
    [InlineData("""{"type":"api-request-shape","shape":{}}""")]
    [InlineData("""{"type":"last-prompt","lastPrompt":"x"}""")]
    [InlineData("""{"type":"cost-state","totalCostUSD":1}""")]
    [InlineData("""{"type":"mode"}""")]
    public void IsBookkeepingLine_ReturnsTrue_ForBookkeepingTypes(string line)
        => TranscriptTailReader.IsBookkeepingLine(line).Should().BeTrue();

    [Theory]
    [InlineData("""{"type":"assistant","message":{}}""")]
    [InlineData("""{"type":"user","message":{}}""")]
    [InlineData("""{"type":"progress"}""")]
    [InlineData("""{"type":"attachment"}""")]
    [InlineData("""{"type":"system","subtype":"compact_boundary"}""")]
    [InlineData("""{"type":"error","message":"x"}""")]
    [InlineData("""{"parentUuid":null,"isSidechain":false,"message":{},"type":"assistant"}""")]
    [InlineData("""{"type":"unterminated""")]
    [InlineData("not json")]
    public void IsBookkeepingLine_ReturnsFalse_ForConversationAndUnknownShapes(
        string line)
        => TranscriptTailReader.IsBookkeepingLine(line).Should().BeFalse();

    [Fact]
    public async Task ScanAsync_WidensUntilTheScanFindsItsTarget()
    {
        // Arrange - the wanted line sits behind 100KB of filler, far outside the first window
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(tempDir, "widen.jsonl");
        await File.WriteAllTextAsync(
            path,
            string.Join("\n", "first", "TARGET", new string('x', 100_000), "last"),
            cancellationToken);

        // Act
        var found = await TranscriptTailReader.ScanAsync(
            path,
            1024,
            tail => tail.Contains("TARGET", StringComparison.Ordinal),
            result => result,
            cancellationToken);

        // Assert
        found.Should().BeTrue();
    }

    [Fact]
    public async Task ScanAsync_DropsThePartialLineAWindowStartsIn()
    {
        // Arrange - a 16-byte window lands inside the first line
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(tempDir, "partial.jsonl");
        await File.WriteAllTextAsync(path, "partial-head-line\nok", cancellationToken);

        // Act
        var tail = await TranscriptTailReader.ScanAsync(
            path,
            16,
            text => text,
            _ => true,
            cancellationToken);

        // Assert
        tail.Should().Be("ok");
    }

    [Fact]
    public async Task ScanAsync_StopsAtTheStartOfTheFile_WhenNothingIsFound()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(tempDir, "none.jsonl");
        await File.WriteAllTextAsync(path, "a\nb\nc", cancellationToken);
        var scans = 0;

        // Act
        var tail = await TranscriptTailReader.ScanAsync(
            path,
            1,
            text =>
            {
                scans++;
                return text;
            },
            _ => false,
            cancellationToken);

        // Assert - the window doubled until it held the whole file, then stopped
        tail.Should().Be("a\nb\nc");
        scans.Should().BeLessThan(10);
    }

    [Fact]
    public async Task ScanAsync_ReturnsDefault_ForAnEmptyFile()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(tempDir, "empty.jsonl");
        await File.WriteAllTextAsync(path, string.Empty, cancellationToken);

        // Act
        var tail = await TranscriptTailReader.ScanAsync(
            path,
            1024,
            text => text,
            _ => true,
            cancellationToken);

        // Assert
        tail.Should().BeNull();
    }
}