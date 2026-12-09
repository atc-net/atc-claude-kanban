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
}