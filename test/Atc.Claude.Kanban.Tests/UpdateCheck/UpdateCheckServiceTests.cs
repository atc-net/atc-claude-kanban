namespace Atc.Claude.Kanban.Tests.UpdateCheck;

/// <summary>
/// Tests for <see cref="UpdateCheckService"/>.
/// </summary>
public sealed class UpdateCheckServiceTests
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(30);

    private readonly JsonSerializerOptions ignoreNullSerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [Fact]
    public async Task NewerVersionOnNuGet_WritesNoticeAndBroadcastsVersionUpdate()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var nugetFeedClient = Substitute.For<INugetFeedClient>();
        nugetFeedClient
            .GetLatestStableVersionAsync(UpdateCheckService.PackageId, Arg.Any<CancellationToken>())
            .Returns(new Version(1, 22, 0));

        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var manager = new SseClientManager();
        var (_, channel) = manager.AddClient();

        using var service = CreateService(nugetFeedClient, new Version(1, 21, 1, 0), output, manager);

        // Act
        await RunCheckAsync(service, cancellationToken);

        // Assert
        channel.Reader.TryRead(out var received).Should().BeTrue();
        received!.Type.Should().Be("version-update");
        received.CurrentVersion.Should().Be("1.21.1");
        received.LatestVersion.Should().Be("1.22.0");

        var notice = output.ToString();
        notice.Should().Contain("Update available");
        notice.Should().Contain("dotnet tool update -g atc-claude-kanban");
    }

    [Fact]
    public async Task SameVersionOnNuGet_WritesAndBroadcastsNothing()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var nugetFeedClient = Substitute.For<INugetFeedClient>();
        nugetFeedClient
            .GetLatestStableVersionAsync(UpdateCheckService.PackageId, Arg.Any<CancellationToken>())
            .Returns(new Version(1, 21, 1));

        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var manager = new SseClientManager();
        var (_, channel) = manager.AddClient();

        using var service = CreateService(nugetFeedClient, new Version(1, 21, 1, 0), output, manager);

        // Act
        await RunCheckAsync(service, cancellationToken);

        // Assert
        channel.Reader.TryRead(out _).Should().BeFalse();
        output.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task DevelopmentVersion_DoesNotAskNuGet()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var nugetFeedClient = Substitute.For<INugetFeedClient>();

        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var manager = new SseClientManager();

        using var service = CreateService(nugetFeedClient, new Version(1, 0, 0, 0), output, manager);

        // Act
        await RunCheckAsync(service, cancellationToken);

        // Assert
        nugetFeedClient.ReceivedCalls().Should().BeEmpty();
        output.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task NuGetFailure_WritesAndBroadcastsNothing()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        using var client = new HttpClient(handler);

        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var manager = new SseClientManager();
        var (_, channel) = manager.AddClient();

        using var service = CreateService(new NugetFeedClient(client), new Version(1, 21, 1, 0), output, manager);

        // Act — should not throw even with a failing HTTP client
        await RunCheckAsync(service, cancellationToken);

        // Assert
        channel.Reader.TryRead(out _).Should().BeFalse();
        output.ToString().Should().BeEmpty();
    }

    [Theory]
    [InlineData("ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK", "1", true)]
    [InlineData("ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK", "true", true)]
    [InlineData("CI", "true", true)]
    [InlineData("ATC_NO_UPDATE_CHECK", "1", false)]
    public void IsUpdateCheckDisabled_HonoursTheOptOutVariableAndCi(
        string name,
        string value,
        bool expected)
    {
        // Act
        var disabled = CliUpdateCheckHelper.IsUpdateCheckDisabled(
            variable => string.Equals(variable, name, StringComparison.Ordinal) ? value : null,
            UpdateCheckService.OptOutEnvironmentVariable);

        // Assert
        disabled.Should().Be(expected);
    }

    [Fact]
    public void SseNotification_VersionUpdate_SerializesCorrectly()
    {
        // Arrange
        var notification = new SseNotification
        {
            Type = "version-update",
            CurrentVersion = "1.4.0",
            LatestVersion = "1.5.0",
        };

        // Act
        var json = JsonSerializer.Serialize(notification, ignoreNullSerializerOptions);

        // Assert
        json.Should().Contain("\"type\":\"version-update\"");
        json.Should().Contain("\"currentVersion\":\"1.4.0\"");
        json.Should().Contain("\"latestVersion\":\"1.5.0\"");
        json.Should().NotContain("\"sessionId\"");
        json.Should().NotContain("\"teamName\"");
    }

    [Fact]
    public void SseNotification_RegularUpdate_OmitsVersionFields()
    {
        // Arrange
        var notification = new SseNotification
        {
            Type = "update",
            SessionId = "session-1",
        };

        // Act
        var json = JsonSerializer.Serialize(notification, ignoreNullSerializerOptions);

        // Assert
        json.Should().Contain("\"type\":\"update\"");
        json.Should().Contain("\"sessionId\":\"session-1\"");
        json.Should().NotContain("\"currentVersion\"");
        json.Should().NotContain("\"latestVersion\"");
    }

    [Fact]
    public void SseClientManager_BroadcastsVersionUpdate()
    {
        // Arrange
        var manager = new SseClientManager();
        var (_, channel) = manager.AddClient();

        // Act
        manager.BroadcastNotification(new SseNotification
        {
            Type = "version-update",
            CurrentVersion = "1.4.0",
            LatestVersion = "1.5.0",
        });

        // Assert
        channel.Reader.TryRead(out var received).Should().BeTrue();
        received!.Type.Should().Be("version-update");
        received.CurrentVersion.Should().Be("1.4.0");
        received.LatestVersion.Should().Be("1.5.0");
    }

    private static UpdateCheckService CreateService(
        INugetFeedClient nugetFeedClient,
        Version currentVersion,
        TextWriter output,
        SseClientManager manager)
        => new(
            nugetFeedClient,
            currentVersion,
            AnsiConsole.Create(new AnsiConsoleSettings
            {
                Ansi = AnsiSupport.No,
                ColorSystem = ColorSystemSupport.NoColors,
                Out = new AnsiConsoleOutput(output),
            }),
            manager,
            NullLogger<UpdateCheckService>.Instance);

    private static async Task RunCheckAsync(
        UpdateCheckService service,
        CancellationToken cancellationToken)
    {
        await service.StartAsync(cancellationToken);
        await service.ExecuteTask!.WaitAsync(CheckTimeout, cancellationToken);
        await service.StopAsync(cancellationToken);
    }
}