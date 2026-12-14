namespace Atc.Claude.Kanban.Extensions;

/// <summary>
/// Extension methods for registering application services.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers all Kanban dashboard services in the DI container.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="claudeDir">Path to the ~/.claude directory.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddKanbanServices(
        this IServiceCollection services,
        string claudeDir)
    {
        services.AddMemoryCache();

        services.AddSingleton(JsonSerializerOptionsFactory.Create());

        services.AddSingleton<SseClientManager>();

        AddTranscriptServices(services, claudeDir);

        services.AddSingleton(sp => new WorkflowService(
            claudeDir,
            sp.GetRequiredService<IMemoryCache>(),
            sp.GetRequiredService<JsonSerializerOptions>(),
            sp.GetRequiredService<SubagentService>()));

        services.AddSingleton(sp => new SessionService(
            claudeDir,
            sp.GetRequiredService<IMemoryCache>(),
            sp.GetRequiredService<JsonSerializerOptions>(),
            sp.GetRequiredService<SubagentService>(),
            sp.GetRequiredService<SessionActivityService>(),
            sp.GetRequiredService<WorkflowService>()));

        services.AddSingleton(sp => new TaskService(
            claudeDir,
            sp.GetRequiredService<SessionService>(),
            sp.GetRequiredService<JsonSerializerOptions>()));

        services.AddSingleton(sp => new TeamService(
            claudeDir,
            sp.GetRequiredService<IMemoryCache>(),
            sp.GetRequiredService<JsonSerializerOptions>()));

        services.AddSingleton(new PlanService(claudeDir));

        services.AddSingleton<IHostedService>(sp => new ClaudeDirectoryWatcher(
                claudeDir,
                sp.GetRequiredService<SseClientManager>(),
                sp.GetRequiredService<IMemoryCache>(),
                sp.GetRequiredService<ILogger<ClaudeDirectoryWatcher>>()));

        return services;
    }

    /// <summary>
    /// Registers the background update check service unless the environment turns it off:
    /// <c>ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK</c> or <c>CI</c> set to <c>1</c> or <c>true</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddUpdateCheckService(
        this IServiceCollection services)
    {
        if (CliUpdateCheckHelper.IsUpdateCheckDisabled(
                Environment.GetEnvironmentVariable,
                UpdateCheckService.OptOutEnvironmentVariable))
        {
            return services;
        }

        services.AddHttpClient();

        services.AddSingleton<IHostedService>(sp => new UpdateCheckService(
            new NugetFeedClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient("UpdateCheck")),
            CliHelper.GetCurrentVersion(),
            AnsiConsole.Console,
            sp.GetRequiredService<SseClientManager>(),
            sp.GetRequiredService<ILogger<UpdateCheckService>>()));

        return services;
    }

    /// <summary>
    /// Registers the services that read session and subagent JSONL transcripts.
    /// </summary>
    private static void AddTranscriptServices(
        IServiceCollection services,
        string claudeDir)
    {
        services.AddSingleton(sp => new SubagentService(
            claudeDir,
            sp.GetRequiredService<IMemoryCache>()));

        services.AddSingleton(sp => new MessageService(
            claudeDir,
            sp.GetRequiredService<IMemoryCache>()));

        services.AddSingleton<CompactPointTracker>();

        services.AddSingleton(sp => new SessionActivityService(
            claudeDir,
            sp.GetRequiredService<IMemoryCache>(),
            sp.GetRequiredService<CompactPointTracker>()));

        services.AddSingleton(sp => new ToolStatsService(
            claudeDir,
            sp.GetRequiredService<IMemoryCache>()));

        services.AddSingleton(new TaskTimelineService(claudeDir));

        services.AddSingleton(sp => new UsageService(
            sp.GetRequiredService<SessionActivityService>(),
            sp.GetRequiredService<SubagentService>()));
    }
}