namespace Atc.Claude.Kanban.Tests;

/// <summary>
/// Tests for <see cref="Program"/>.
/// </summary>
public sealed class ProgramTests
{
    private const string Home = "C:\\Users\\test";

    [Fact]
    public void ResolveDefaultClaudeDir_ReturnsHomeClaude_WhenNoEnvSet()
    {
        // Act
        var result = Program.ResolveDefaultClaudeDir(configDir: null, claudeDirEnv: null, Home);

        // Assert
        result.Should().Be(Path.Combine(Home, ".claude"));
    }

    [Fact]
    public void ResolveDefaultClaudeDir_PrefersConfigDir_OverClaudeDir()
    {
        // Act
        var result = Program.ResolveDefaultClaudeDir("/data/config", "/data/claude", Home);

        // Assert
        result.Should().Be("/data/config");
    }

    [Fact]
    public void ResolveDefaultClaudeDir_FallsBackToClaudeDir_WhenConfigDirEmpty()
    {
        // Act
        var result = Program.ResolveDefaultClaudeDir(configDir: "", claudeDirEnv: "/data/claude", Home);

        // Assert
        result.Should().Be("/data/claude");
    }

    [Fact]
    public void ResolveDefaultClaudeDir_ExpandsLeadingTilde()
    {
        // Act
        var result = Program.ResolveDefaultClaudeDir("~/.claude-work", claudeDirEnv: null, Home);

        // Assert
        result.Should().Be(Home + "/.claude-work");
    }

    [Theory]
    [InlineData("-v")]
    [InlineData("--version")]
    public void ParseArguments_ShowsTheVersion_ForVersionOption(string option)
    {
        // Act
        var options = Program.ParseArguments(["--port", "8080", option], Home);

        // Assert
        options.ShowVersion.Should().BeTrue();
    }

    [Fact]
    public void ParseArguments_DoesNotShowTheVersion_WithoutVersionOption()
    {
        // Act
        var options = Program.ParseArguments(["--port", "8080", "--open"], Home);

        // Assert
        options.ShowVersion.Should().BeFalse();
        options.Port.Should().Be(8080);
        options.OpenBrowser.Should().BeTrue();
        options.ClaudeDir.Should().Be(Home);
    }

    [Fact]
    public void GetDisplayVersion_IsTheVersionWithoutBuildMetadata()
    {
        // Act
        var version = Program.GetDisplayVersion();

        // Assert
        version.Should().NotContain("+");
        version.Should().StartWith(typeof(Program).Assembly.GetName().Version!.ToString(3));
    }

    [Theory]
    [InlineData("--port", "--port must have a value.")]
    [InlineData("--port --open", "--port must have a value.")]
    [InlineData("--port abc", "--port must be a number between 1 and 65535.")]
    [InlineData("--port 0", "--port must be a number between 1 and 65535.")]
    [InlineData("--port 65536", "--port must be a number between 1 and 65535.")]
    [InlineData("--port -1", "--port must be a number between 1 and 65535.")]
    [InlineData("--dir", "--dir must have a value.")]
    [InlineData("--dir --open", "--dir must have a value.")]
    [InlineData("--port abc --dir", "--port must be a number between 1 and 65535.")]
    [InlineData("--bogus", "Unknown option --bogus.")]
    [InlineData("--prot 3500", "Unknown option --prot.")]
    [InlineData("-x", "Unknown option -x.")]
    [InlineData("3500", "Unknown argument 3500.")]
    [InlineData("--open --bogus --port abc", "Unknown option --bogus.")]
    public void ParseArguments_NamesTheOption_WhenItIsWrong(
        string commandLine,
        string expectedError)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(commandLine);

        // Act
        var options = Program.ParseArguments(commandLine.Split(' '), Home);

        // Assert
        options.Error.Should().Be(expectedError);
    }

    [Fact]
    public void ParseArguments_HasNoError_ForValidOptions()
    {
        // Act
        var options = Program.ParseArguments(
            ["--port", "65535", "--dir", "/data/claude", "--open", "--no-update-check"],
            Home);

        // Assert
        options.Error.Should().BeNull();
        options.Port.Should().Be(65535);
        options.ExplicitPort.Should().BeTrue();
        options.ClaudeDir.Should().Be("/data/claude");
        options.NoUpdateCheck.Should().BeTrue();
    }

    [Fact]
    public void ParseArguments_ShowsTheVersion_EvenWithAnUnknownOption()
    {
        // Act
        var options = Program.ParseArguments(["--bogus", "--version"], Home);

        // Assert
        options.ShowVersion.Should().BeTrue();
        options.Error.Should().Be("Unknown option --bogus.");
    }

    [Fact]
    public void GetPortInUseError_NamesThePortOption_WhenThePortIsInUse()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        // Act
        var error = Program.GetPortInUseError(port);

        // Assert
        error.Should().Be("--port " + port.ToString(CultureInfo.InvariantCulture) + " is already in use.");
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    public void ParseArguments_ShowsTheHelp_ForHelpOption(string option)
    {
        // Act
        var options = Program.ParseArguments(["--port", "8080", option], Home);

        // Assert
        options.ShowHelp.Should().BeTrue();
        options.Error.Should().BeNull();
    }

    [Fact]
    public void GetHelpText_ListsTheToolTheOptionsAndTheVariable()
    {
        // Act
        var help = Program.GetHelpText();

        // Assert
        help.Should().StartWith("atc-claude-kanban " + Program.GetDisplayVersion());
        help.Should().Contain("--port <number>");
        help.Should().Contain("--dir <folder>");
        help.Should().Contain("--open");
        help.Should().Contain("--no-update-check");
        help.Should().Contain("-v, --version");
        help.Should().Contain("-h, --help");
        help.Should().Contain("ATC_CLAUDE_KANBAN_NO_UPDATE_CHECK=1");
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    public void Main_ShowsTheHelpAndExitsWithZero_WithoutStartingTheDashboard(
        string option)
    {
        // Act
        var exitCode = Program.Main([option]);

        // Assert
        exitCode.Should().Be(ConsoleExitStatusCodes.Success);
    }
}