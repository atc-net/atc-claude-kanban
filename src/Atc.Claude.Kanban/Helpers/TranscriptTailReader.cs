namespace Atc.Claude.Kanban.Helpers;

/// <summary>
/// Reads the end of a JSONL transcript, widening the window until the caller finds what it
/// is looking for.
/// </summary>
/// <remarks>
/// Claude Code writes large bookkeeping lines after the conversation: whole API request
/// bodies, request shapes and big attachments, some over a megabyte. A fixed-size tail read
/// therefore often holds no conversation entry at all, and the caller then sees a session as
/// stopped while it works. The window doubles until the caller's scan succeeds, the start of
/// the file is reached, or <see cref="MaxTailReadSize"/> is read.
/// </remarks>
public static class TranscriptTailReader
{
    /// <summary>
    /// The largest window a widening read reaches before giving up.
    /// </summary>
    public const int MaxTailReadSize = 1_048_576;

    private const string TypePrefix = "{\"type\":\"";

    /// <summary>
    /// Entry types that carry conversation data: messages, tool calls and results, the
    /// working directory and git branch, goal events and errors. A line of any other type that
    /// opens with its type name is bookkeeping.
    /// </summary>
    private static readonly string[] ConversationEntryTypes =
    [
        "assistant",
        "user",
        "progress",
        "attachment",
        "system",
        "error",
    ];

    /// <summary>
    /// Reads the end of a transcript and scans it, doubling the window until
    /// <paramref name="isFound"/> accepts the scan result. The partial line a window starts in
    /// is dropped, so a scan only ever sees complete lines.
    /// </summary>
    /// <typeparam name="T">The scan result type.</typeparam>
    /// <param name="filePath">Absolute path to the JSONL transcript.</param>
    /// <param name="initialSize">The first window size in bytes.</param>
    /// <param name="scan">Scans the tail text and returns its result.</param>
    /// <param name="isFound">Returns <see langword="true"/> when the result needs no wider window.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The result of the last scan, or the default value when the file is empty.</returns>
    public static async Task<T?> ScanAsync<T>(
        string filePath,
        int initialSize,
        Func<string, T> scan,
        Func<T, bool> isFound,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(isFound);

        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);

        var fileLength = stream.Length;
        if (fileLength == 0)
        {
            return default;
        }

        var size = System.Math.Max(1, initialSize);

        while (true)
        {
            var window = (int)System.Math.Min(size, fileLength);
            var start = fileLength - window;
            stream.Seek(start, SeekOrigin.Begin);

            var buffer = new byte[window];
            var bytesRead = await stream.ReadAtLeastAsync(buffer.AsMemory(0, window), window, throwOnEndOfStream: false, cancellationToken);
            var tail = System.Text.Encoding.UTF8.GetString(buffer, 0, bytesRead);

            if (start > 0)
            {
                var firstNewline = tail.IndexOf('\n', StringComparison.Ordinal);
                tail = firstNewline < 0 ? string.Empty : tail[(firstNewline + 1)..];
            }

            var result = scan(tail);
            if (isFound(result) || start == 0 || size >= MaxTailReadSize)
            {
                return result;
            }

            size = (int)System.Math.Min((long)size * 2, MaxTailReadSize);
        }
    }

    /// <summary>
    /// Returns whether a transcript line is bookkeeping that carries no conversation data,
    /// judged from its opening bytes so the line is never parsed. Only a line that opens with
    /// its <c>type</c> field can be judged this way; any other line is treated as conversation.
    /// </summary>
    /// <param name="line">A transcript line, trimmed.</param>
    /// <returns><see langword="true"/> for a bookkeeping line that a scan can skip unparsed.</returns>
    public static bool IsBookkeepingLine(ReadOnlySpan<char> line)
    {
        if (!line.StartsWith(TypePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = line[TypePrefix.Length..];
        var end = rest.IndexOf('"');
        if (end <= 0)
        {
            return false;
        }

        var entryType = rest[..end];

        foreach (var conversationType in ConversationEntryTypes)
        {
            if (entryType.Equals(conversationType, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}