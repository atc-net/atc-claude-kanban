namespace Atc.Claude.Kanban.Services;

/// <summary>
/// One automatic compaction found in a transcript.
/// </summary>
/// <param name="Key">Identifies the compaction across transcripts: the entry's <c>uuid</c>, which a
/// successor transcript repeats, or its timestamp and size when it has none.</param>
/// <param name="Model">The model of the last turn before the compaction.</param>
/// <param name="Timestamp">When the compaction happened.</param>
/// <param name="PreTokens">The context size that triggered it.</param>
public sealed record CompactionSample(
    string Key,
    string Model,
    DateTimeOffset Timestamp,
    long PreTokens);