using System.Globalization;

namespace Ares.GameDataExtract.Registry;

/// <summary>A single deduplicated unresolved asset reference recorded during extraction.</summary>
/// <param name="Category">Subsystem or table category that encountered the reference.</param>
/// <param name="AssetPath">Unresolved asset or package path.</param>
/// <param name="Count">Number of times this reference failed to resolve.</param>
/// <param name="SampleSource">First source object path that referenced it, if known.</param>
internal sealed record UnresolvedReferenceEntry(string Category, string AssetPath, int Count, string? SampleSource);

/// <summary>
/// Collects unresolved asset references encountered during an extraction run and writes a concise warning summary.
/// </summary>
internal sealed class UnresolvedReferencesReport
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Category, string AssetPath), (int Count, string? SampleSource)> _entries = [];
    private int _totalCount;

    /// <summary>Total number of unresolved reference occurrences recorded.</summary>
    public int TotalCount
    {
        get
        {
            lock (_lock)
            {
                return _totalCount;
            }
        }
    }

    /// <summary>Number of unique <c>(Category, AssetPath)</c> pairs recorded.</summary>
    public int UniqueCount
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Records an unresolved asset reference.</summary>
    public void Record(string category, string assetPath, string? source = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetPath);

        lock (_lock)
        {
            _totalCount++;
            (string, string) key = (category, assetPath);
            if (_entries.TryGetValue(key, out (int Count, string? SampleSource) existing))
            {
                _entries[key] = (existing.Count + 1, existing.SampleSource ?? source);
            }
            else
            {
                _entries[key] = (1, source);
            }
        }
    }

    /// <summary>Returns recorded entries sorted by category, descending count, and asset path.</summary>
    public IReadOnlyList<UnresolvedReferenceEntry> GetEntries()
    {
        lock (_lock)
        {
            return
            [
                .. _entries
                    .Select(pair => new UnresolvedReferenceEntry(pair.Key.Category, pair.Key.AssetPath, pair.Value.Count, pair.Value.SampleSource))
                    .OrderBy(entry => entry.Category, StringComparer.Ordinal)
                    .ThenByDescending(entry => entry.Count)
                    .ThenBy(entry => entry.AssetPath, StringComparer.Ordinal),
            ];
        }
    }

    /// <summary>Writes a clear per-run summary of unresolved asset references to <paramref name="output"/>.</summary>
    public void WriteSummary(TextWriter output, int maxExamples = 20)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfNegative(maxExamples);

        IReadOnlyList<UnresolvedReferenceEntry> entries = GetEntries();
        if (entries.Count == 0)
        {
            output.WriteLine("Unresolved asset references: 0");
            return;
        }

        int total = entries.Sum(entry => entry.Count);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Warning: Unresolved asset references: {total} total ({entries.Count} unique)"));

        foreach (IGrouping<string, UnresolvedReferenceEntry> group in entries.GroupBy(entry => entry.Category, StringComparer.Ordinal))
        {
            int groupTotal = group.Sum(entry => entry.Count);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  [{group.Key}] {groupTotal} total ({group.Count()} unique)"));
        }

        int shown = Math.Min(maxExamples, entries.Count);
        for (int i = 0; i < shown; i++)
        {
            UnresolvedReferenceEntry entry = entries[i];
            string sourceSuffix = string.IsNullOrEmpty(entry.SampleSource) ? "" : $" (from {entry.SampleSource})";
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  - {entry.Category}: {entry.AssetPath} x{entry.Count}{sourceSuffix}"));
        }

        if (entries.Count > shown)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  ... and {entries.Count - shown} more unique unresolved references"));
        }
    }
}
