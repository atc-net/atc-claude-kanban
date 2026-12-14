namespace Atc.Claude.Kanban.Tests.Helpers;

/// <summary>
/// Tests for <see cref="ContextWindowResolver"/>. Expected windows are the ones Anthropic lists
/// per model (models overview, checked 2026-12-14).
/// </summary>
public sealed class ContextWindowResolverTests
{
    [Theory]
    [InlineData("claude-fable-5-2", 1_000_000)]
    [InlineData("claude-mythos-5-1", 1_000_000)]
    [InlineData("claude-opus-5-5", 1_000_000)]
    [InlineData("claude-opus-5", 1_000_000)]
    [InlineData("claude-opus-4-8", 1_000_000)]
    [InlineData("claude-opus-4-7", 1_000_000)]
    [InlineData("claude-opus-4-6", 1_000_000)]
    [InlineData("claude-sonnet-5-5", 1_000_000)]
    [InlineData("claude-sonnet-4-6", 1_000_000)]
    [InlineData("claude-haiku-5-5", 1_000_000)]
    [InlineData("claude-opus-4-5-20251101", 200_000)]
    [InlineData("claude-opus-4-1-20250805", 200_000)]
    [InlineData("claude-opus-4-20250514", 200_000)]
    [InlineData("claude-sonnet-4-5-20250929", 200_000)]
    [InlineData("claude-sonnet-4-20250514", 200_000)]
    [InlineData("claude-haiku-4-5-20251001", 200_000)]
    [InlineData("claude-3-5-haiku-20241022", 200_000)]
    public void GetWindowTokens_ReturnsTheModelsWindow(
        string model,
        long expectedWindow)
        => ContextWindowResolver.GetWindowTokens(model, contextTokens: 1_000).Should().Be(expectedWindow);

    [Theory]
    [InlineData("claude-opus-4-9")]
    [InlineData("claude-sonnet-6")]
    [InlineData("claude-something-new")]
    public void GetWindowTokens_Gives1M_ForAClaudeIdItDoesNotKnow(string model)
        => ContextWindowResolver.GetWindowTokens(model, contextTokens: 1_000).Should().Be(1_000_000);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<synthetic>")]
    public void GetWindowTokens_Gives200K_WithoutAClaudeModel(string? model)
        => ContextWindowResolver.GetWindowTokens(model, contextTokens: 1_000).Should().Be(200_000);

    [Theory]
    [InlineData(null)]
    [InlineData("claude-sonnet-4-5-20250929")]
    public void GetWindowTokens_Gives1M_WhenTheContextIsLargerThan200K(
        string? model)
        => ContextWindowResolver.GetWindowTokens(model, contextTokens: 200_001).Should().Be(1_000_000);
}