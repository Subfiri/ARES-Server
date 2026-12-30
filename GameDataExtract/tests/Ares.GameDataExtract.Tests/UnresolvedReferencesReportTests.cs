using Ares.GameDataExtract.Registry;

namespace Ares.GameDataExtract.Tests;

/// <summary>Unit tests for <see cref="UnresolvedReferencesReport"/>.</summary>
public sealed class UnresolvedReferencesReportTests
{
    [Fact]
    public void WriteSummary_reports_zero_when_empty()
    {
        UnresolvedReferencesReport report = new();
        using StringWriter output = new();

        report.WriteSummary(output);

        Assert.Equal(0, report.TotalCount);
        Assert.Equal(0, report.UniqueCount);
        Assert.Equal("Unresolved asset references: 0", output.ToString().Trim());
    }

    [Fact]
    public void Record_deduplicates_and_groups_by_category_and_path()
    {
        UnresolvedReferencesReport report = new();
        report.Record("Items", "/Game/Items/DA_Missing", "/Game/Loot/TableA");
        report.Record("Items", "/Game/Items/DA_Missing", "/Game/Loot/TableB");
        report.Record("Audio", "/Game/Audio/MissingCue");

        Assert.Equal(3, report.TotalCount);
        Assert.Equal(2, report.UniqueCount);

        using StringWriter output = new();
        report.WriteSummary(output);
        string text = output.ToString();

        Assert.Contains("Warning: Unresolved asset references: 3 total (2 unique)", text, StringComparison.Ordinal);
        Assert.Contains("[Audio] 1 total (1 unique)", text, StringComparison.Ordinal);
        Assert.Contains("[Items] 2 total (1 unique)", text, StringComparison.Ordinal);
        Assert.Contains("Items: /Game/Items/DA_Missing x2 (from /Game/Loot/TableA)", text, StringComparison.Ordinal);
        Assert.Contains("Audio: /Game/Audio/MissingCue x1", text, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteSummary_truncates_examples_past_limit()
    {
        UnresolvedReferencesReport report = new();
        for (int i = 0; i < 5; i++)
        {
            report.Record("Meshes", $"/Game/Meshes/Missing_{i}");
        }

        using StringWriter output = new();
        report.WriteSummary(output, maxExamples: 2);
        string text = output.ToString();

        Assert.Contains("Warning: Unresolved asset references: 5 total (5 unique)", text, StringComparison.Ordinal);
        Assert.Contains("... and 3 more unique unresolved references", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Record_is_thread_safe_under_parallel_writes()
    {
        UnresolvedReferencesReport report = new();
        Parallel.For(0, 200, i => report.Record("Textures", $"/Game/Tex/T_{i % 10}"));

        Assert.Equal(200, report.TotalCount);
        Assert.Equal(10, report.UniqueCount);
    }
}
