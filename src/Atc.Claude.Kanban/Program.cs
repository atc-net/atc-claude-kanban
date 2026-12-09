namespace Atc.Claude.Kanban;

/// <summary>
/// Entry point — parses CLI arguments, wires up DI, and launches the Kestrel web server.
/// </summary>
public static class Program
{
    private const int DefaultPort = 3541;
    private const int MaxPortAttempts = 10;
    private const int MinPort = 1;
    private const int MaxPort = 65535;

    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        System.Console.OutputEncoding = System.Text.Encoding.UTF8;

        var options = ParseArguments(
            args,
            ResolveDefaultClaudeDir(
                Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),
                Environment.GetEnvironmentVariable("CLAUDE_DIR"),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));

        if (options.ShowHelp)
        {
            System.Console.WriteLine(GetHelpText());
            return ConsoleExitStatusCodes.Success;
        }

        if (options.ShowVersion)
        {
            System.Console.WriteLine(GetDisplayVersion());
            return ConsoleExitStatusCodes.Success;
        }

        if (options.Error is not null)
        {
            WriteError(options.Error, "Use --help to see the options.");
            return ConsoleExitStatusCodes.Failure;
        }

        if (options.ExplicitPort)
        {
            var portError = GetPortInUseError(options.Port);
            if (portError is not null)
            {
                WriteError(portError, "Release the port or omit --port to auto-select.");
                return ConsoleExitStatusCodes.Failure;
            }
        }
        else
        {
            options = options with { Port = FindAvailablePort(options.Port) };
        }

        RunServer(options, args);
        return ConsoleExitStatusCodes.Success;
    }

    /// <summary>
    /// Parses the command-line arguments. An argument it does not know is an error.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="defaultClaudeDir">The data directory used when no <c>--dir</c> is given.</param>
    /// <returns>The parsed options.</returns>
    internal static CliOptions ParseArguments(
        string[] args,
        string defaultClaudeDir)
    {
        var options = new CliOptions
        {
            Port = DefaultPort,
            ExplicitPort = false,
            OpenBrowser = false,
            ClaudeDir = defaultClaudeDir,
            NoUpdateCheck = false,
            ShowVersion = false,
            ShowHelp = false,
        };

        var i = 0;
        while (i < args.Length)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--port" or "--dir" when !HasValue(args, i):
                    options = WithError(options, $"{arg} must have a value.");
                    break;

                case "--port":
                    i++;
                    options = WithPort(options, args[i]);
                    break;

                case "--dir":
                    i++;
                    options = options with { ClaudeDir = args[i] };
                    break;

                case "--open":
                    options = options with { OpenBrowser = true };
                    break;

                case "--no-update-check":
                    options = options with { NoUpdateCheck = true };
                    break;

                case "-h" or "--help":
                    options = options with { ShowHelp = true };
                    break;

                case "-v" or "--version":
                    options = options with { ShowVersion = true };
                    break;

                default:
                    options = WithError(
                        options,
                        arg.StartsWith('-') ? $"Unknown option {arg}." : $"Unknown argument {arg}.");
                    break;
            }

            i++;
        }

        return options;
    }

    private static CliOptions WithPort(
        CliOptions options,
        string value)
        => int.TryParse(value, out var port) && port is >= MinPort and <= MaxPort
            ? options with { Port = port, ExplicitPort = true }
            : WithError(options, "--port must be a number between 1 and 65535.");

    /// <summary>
    /// Keeps the first error, so the message is about the first wrong option on the command line.
    /// </summary>
    private static CliOptions WithError(
        CliOptions options,
        string error)
        => options.Error is null
            ? options with { Error = error }
            : options;

    /// <summary>
    /// Tells whether an explicit <c>--port</c> is already in use.
    /// </summary>
    /// <param name="port">The port given with <c>--port</c>.</param>
    /// <returns>The error to show when the port is in use; otherwise <see langword="null"/>.</returns>
    internal static string? GetPortInUseError(int port)
    {
        try
        {
            using var listener = new TcpListener(
                System.Net.IPAddress.Loopback,
                port);

            listener.Start();
            listener.Stop();

            return null;
        }
        catch (SocketException)
        {
            return $"--port {port.ToString(CultureInfo.InvariantCulture)} is already in use.";
        }
    }

    /// <summary>
    /// Gets the version shown by the startup banner and by <c>--version</c>: the informational
    /// version without its build metadata (the part after <c>+</c>).
    /// </summary>
    /// <returns>The version, or <c>dev</c> when the assembly has none.</returns>
    internal static string GetDisplayVersion()
        => typeof(Program).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0] ?? "dev";

    /// <summary>
    /// Gets the text shown by <c>-h</c> and <c>--help</c>: the tool and its version, the options and the
    /// environment variable that turns the update check off.
    /// </summary>
    /// <returns>The help text.</returns>
    internal static string GetHelpText()
        => $"""
            atc-claude-kanban {GetDisplayVersion()}

            Usage: atc-claude-kanban [options]

            Options:
              --port <number>    Port to listen on (default: 3541, or the next free port)
              --dir <folder>     Claude directory to watch (default: ~/.claude)
              --open             Open the dashboard in the browser
              --no-update-check  Skip the NuGet update check on startup
              -v, --version      Print the version and exit
              -h, --help         Show the options and exit

            Environment variables:
              ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK=1  Skip the NuGet update check on startup
            """;

    /// <summary>
    /// Resolves the default ~/.claude data directory used when no <c>--dir</c> flag is given.
    /// Precedence: <c>CLAUDE_CONFIG_DIR</c> &gt; <c>CLAUDE_DIR</c> &gt; <c>{home}/.claude</c>.
    /// A leading <c>~</c> in an env value is expanded to the home directory.
    /// </summary>
    /// <param name="configDir">Value of the CLAUDE_CONFIG_DIR environment variable, if any.</param>
    /// <param name="claudeDirEnv">Value of the CLAUDE_DIR environment variable, if any.</param>
    /// <param name="homeDirectory">The user's home directory.</param>
    /// <returns>The resolved data directory path.</returns>
    internal static string ResolveDefaultClaudeDir(
        string? configDir,
        string? claudeDirEnv,
        string homeDirectory)
    {
        var configured = !string.IsNullOrEmpty(configDir) ? configDir : claudeDirEnv;
        if (!string.IsNullOrEmpty(configured))
        {
            return configured.StartsWith('~')
                ? homeDirectory + configured[1..]
                : configured;
        }

        return Path.Combine(homeDirectory, ".claude");
    }

    /// <summary>
    /// Tells whether the option at <paramref name="index"/> is followed by a value: an argument that is
    /// not another option (a negative number counts as a value, so <c>--port -1</c> is refused as out of range).
    /// </summary>
    private static bool HasValue(
        string[] args,
        int index)
        => index + 1 < args.Length &&
           (!args[index + 1].StartsWith('-') || int.TryParse(args[index + 1], out _));

    private static void WriteError(
        string message,
        string? hint)
    {
        System.Console.WriteLine();
        System.Console.WriteLine($"  \e[31m\u2717\e[0m  \e[97m{message}\e[0m");

        if (hint is not null)
        {
            System.Console.WriteLine($"     \e[90m{hint}\e[0m");
        }

        System.Console.WriteLine();
    }

    private static int FindAvailablePort(int startPort)
    {
        for (var attempt = 0; attempt < MaxPortAttempts; attempt++)
        {
            var candidatePort = startPort + attempt;

            try
            {
                using var listener = new TcpListener(
                    System.Net.IPAddress.Loopback,
                    candidatePort);

                listener.Start();
                listener.Stop();

                return candidatePort;
            }
            catch (SocketException)
            {
                System.Console.WriteLine($"Port {candidatePort} is in use, trying {candidatePort + 1}...");
            }
        }

        // All attempts exhausted — return the last tried port and let Kestrel fail with a clear error
        return startPort + MaxPortAttempts - 1;
    }

    private static void RunServer(
        CliOptions options,
        string[] args)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.WebHost.UseUrls($"http://localhost:{options.Port}");

        // Set a short shutdown timeout so Ctrl+C doesn't hang waiting for SSE connections
        builder.WebHost.UseShutdownTimeout(TimeSpan.FromSeconds(3));

        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Logging.AddFilter("Atc.Claude.Kanban", LogLevel.Information);

        // Suppress verbose stack traces from the host when port binding fails (auto-port handles this)
        builder.Logging.AddFilter("Microsoft.Extensions.Hosting.Internal.Host", LogLevel.Critical);

        builder.Services.AddKanbanServices(options.ClaudeDir);
        builder.Services.AddEndpointDefinitions(typeof(Program));

        if (!options.NoUpdateCheck)
        {
            builder.Services.AddUpdateCheckService();
        }

        var app = builder.Build();

        app.UseEndpointDefinitions();
        app.UseEmbeddedStaticFiles();

        var url = $"http://localhost:{options.Port}";

        StartupBanner.Print(url, options.ClaudeDir, GetDisplayVersion());

        if (options.OpenBrowser)
        {
            TryOpenBrowser(url);
        }

        app.Run();
    }

    private static void TryOpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch (InvalidOperationException)
        {
            // Best-effort — browser open may fail in headless environments
        }
        catch (Win32Exception)
        {
            // Best-effort — browser open may fail on some platforms
        }
    }
}