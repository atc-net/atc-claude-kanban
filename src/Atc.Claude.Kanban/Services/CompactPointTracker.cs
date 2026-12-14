namespace Atc.Claude.Kanban.Services;

/// <summary>
/// Learns, per model, the context size at which Claude Code compacts a conversation by itself,
/// from the <c>compact_boundary</c> entries the transcript scans come across.
/// </summary>
/// <remarks>
/// The point is learned rather than fixed because it differs by model and by Claude Code version,
/// and a user can move it. Opus 5.5 on Claude Code 2.1.336 and later compacts at about 367K,
/// well before its 1M window, while earlier versions compacted anywhere from about 200K to 970K.
/// The median of the latest few is used, so a stray early or late compaction barely moves it.
/// </remarks>
public sealed class CompactPointTracker
{
    /// <summary>
    /// How many of a model's latest automatic compactions the point is the median of.
    /// </summary>
    public const int SampleSize = 10;

    /// <summary>
    /// The fewest automatic compactions a model needs before a point is given for it.
    /// </summary>
    public const int MinimumSamples = 3;

    private readonly Lock syncRoot = new();
    private readonly HashSet<string> seenKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<CompactionSample>> samplesByModel = new(StringComparer.Ordinal);

    /// <summary>
    /// Records automatic compactions. A compaction already recorded is ignored, which happens on
    /// every rescan of a transcript and when a successor transcript repeats its parent's entry.
    /// </summary>
    /// <param name="samples">The compactions found in one transcript.</param>
    public void Record(IEnumerable<CompactionSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);

        lock (syncRoot)
        {
            foreach (var sample in samples.Where(sample => seenKeys.Add(sample.Key)))
            {
                if (!samplesByModel.TryGetValue(sample.Model, out var modelSamples))
                {
                    modelSamples = [];
                    samplesByModel[sample.Model] = modelSamples;
                }

                modelSamples.Add(sample);
            }
        }
    }

    /// <summary>
    /// Returns the context size at which the model is expected to compact: the median of its
    /// latest <see cref="SampleSize"/> automatic compactions.
    /// </summary>
    /// <param name="model">The model id.</param>
    /// <returns>The compaction point in tokens, or null with fewer than <see cref="MinimumSamples"/> compactions.</returns>
    public long? GetCompactPoint(string? model)
    {
        if (string.IsNullOrEmpty(model))
        {
            return null;
        }

        long[] latest;

        lock (syncRoot)
        {
            if (!samplesByModel.TryGetValue(model, out var modelSamples) ||
                modelSamples.Count < MinimumSamples)
            {
                return null;
            }

            latest = modelSamples
                .OrderByDescending(static sample => sample.Timestamp)
                .Take(SampleSize)
                .Select(static sample => sample.PreTokens)
                .Order()
                .ToArray();
        }

        var middle = latest.Length / 2;
        return latest.Length % 2 == 1
            ? latest[middle]
            : (latest[middle - 1] + latest[middle]) / 2;
    }
}