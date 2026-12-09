namespace Atc.Claude.Kanban.UpdateCheck.Services;

/// <summary>
/// Background service that checks NuGet for a newer version after startup and, when there is one,
/// shows an "Update available" notice in the console and in the dashboard.
/// </summary>
public sealed partial class UpdateCheckService : BackgroundService
{
    /// <summary>
    /// The NuGet package id of the tool.
    /// </summary>
    public const string PackageId = "atc-claude-kanban";

    /// <summary>
    /// The environment variable that turns the update check off when it is <c>1</c> or <c>true</c>.
    /// </summary>
    public const string OptOutEnvironmentVariable = "ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK";

    private static readonly TimeSpan StartupDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// The time the NuGet lookup may take. Nothing waits for it, so it can be longer than
    /// <see cref="CliUpdateCheckHelper.DefaultBudget"/>, which keeps a command-line tool from being held up.
    /// </summary>
    private static readonly TimeSpan LookupBudget = TimeSpan.FromSeconds(10);

    private readonly INugetFeedClient nugetFeedClient;
    private readonly Version currentVersion;
    private readonly IAnsiConsole console;
    private readonly SseClientManager sseClientManager;
    private readonly ILogger<UpdateCheckService> logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateCheckService"/> class.
    /// </summary>
    /// <param name="nugetFeedClient">The client the latest version is looked up with.</param>
    /// <param name="currentVersion">The version of the running tool.</param>
    /// <param name="console">The console the update notice is written to.</param>
    /// <param name="sseClientManager">The SSE client manager for broadcasting updates.</param>
    /// <param name="logger">The logger instance.</param>
    public UpdateCheckService(
        INugetFeedClient nugetFeedClient,
        Version currentVersion,
        IAnsiConsole console,
        SseClientManager sseClientManager,
        ILogger<UpdateCheckService> logger)
    {
        this.nugetFeedClient = nugetFeedClient;
        this.currentVersion = currentVersion;
        this.console = console;
        this.sseClientManager = sseClientManager;
        this.logger = logger;
    }

    /// <summary>
    /// Executes the version check on startup.
    /// Completes after the check finishes (does not run for the lifetime of the app).
    /// </summary>
    /// <param name="stoppingToken">The cancellation token for application shutdown.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Update check must never crash the application")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Small delay to let the startup banner and watcher messages print first
            await Task.Delay(StartupDelay, stoppingToken);
            await CheckForUpdateAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Shutdown requested — expected
        }
        catch (Exception ex)
        {
            // Never let update check crash the application
            LogUpdateCheckFailed(ex);
        }
    }

    private async Task CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        if (CliUpdateCheckHelper.IsDevelopmentVersion(currentVersion))
        {
            return;
        }

        LogUpdateCheckStarted();

        var latestVersion = await CliUpdateCheckHelper.TryGetNewerVersionAsync(
            nugetFeedClient,
            PackageId,
            currentVersion,
            LookupBudget,
            cancellationToken);

        if (latestVersion is null)
        {
            return;
        }

        var current = ToThreePartVersion(currentVersion);
        var latest = ToThreePartVersion(latestVersion);

        LogUpdateAvailable(current.ToString(), latest.ToString());

        CliUpdateCheckHelper.WriteUpdateAvailable(console, PackageId, current, latest);

        sseClientManager.BroadcastNotification(new SseNotification
        {
            Type = "version-update",
            CurrentVersion = current.ToString(),
            LatestVersion = latest.ToString(),
        });
    }

    /// <summary>
    /// The running tool reports its file version, which has four parts (1.21.1.0);
    /// the startup banner and the dashboard show three.
    /// </summary>
    private static Version ToThreePartVersion(Version version)
        => new(version.Major, version.Minor, System.Math.Max(version.Build, 0));
}