using System.Text.Json;
using Ares.GameDataExtract.Properties;

namespace Ares.GameDataExtract.Tests;

/// <summary>Focused unit tests for <see cref="InspectCommand"/> CLI option parsing and error handling.</summary>
public sealed class InspectCommandTests
{
    private static readonly (string Text, object Value)[] s_printed =
    [
        ("[0.25,1]", new[] { 0.25f, 1f }),
        ("[1.5,-2]", new[] { 1.5, -2 }),
        ("[1,2,3,4]", new uint[] { 1, 2, 3, 4 }),
        ("[\"Infinity\",0]", new[] { float.PositiveInfinity, 0f }),
        ("\"NaN\"", double.NaN),
        ("\"Close\"", new TextValue(TextHistory.Base, "Menu", "CloseButton", "Close")),
        ("{\"table\":\"ST_Items\",\"key\":\"Name\"}", new TextValue(TextHistory.StringTableEntry, "ST_Items", "Name", "")),
    ];

    [Fact]
    public void Help_flag_prints_usage_and_succeeds_for_list_and_inspect()
    {
        using StringWriter output = new();
        using StringWriter error = new();

        int listCode = InspectCommand.RunList(["--help"], output, error);
        int inspectCode = InspectCommand.RunInspect(["--help"], output, error);

        Assert.Equal(ExtractCommand.Success, listCode);
        Assert.Equal(ExtractCommand.Success, inspectCode);
        Assert.Contains("list --game", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("inspect --game", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(error.ToString());
    }

    [Fact]
    public void Unknown_option_returns_usage_error()
    {
        using StringWriter output = new();
        using StringWriter error = new();

        int listCode = InspectCommand.RunList(["--game", "g", "--keys", "k", "--bogus", "x"], output, error);
        int inspectCode = InspectCommand.RunInspect(["--game", "g", "--keys", "k", "--packages", "p", "--bogus", "x"], output, error);

        Assert.Equal(ExtractCommand.UsageError, listCode);
        Assert.Equal(ExtractCommand.UsageError, inspectCode);
        Assert.Contains("bogus", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_required_options_return_usage_error()
    {
        using StringWriter output = new();
        using StringWriter error = new();

        Assert.Equal(ExtractCommand.UsageError, InspectCommand.RunList(["--keys", "k"], output, error));
        Assert.Equal(ExtractCommand.UsageError, InspectCommand.RunInspect(["--game", "g", "--keys", "k"], output, error));
        Assert.Contains("--game is required", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("--packages is required", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_game_directory_returns_usage_error_without_throwing()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        string missing = Path.Combine(Path.GetTempPath(), $"ares-missing-{Guid.NewGuid():N}");

        int code = InspectCommand.RunList(["--game", missing, "--keys", "keys.txt"], output, error);

        Assert.Equal(ExtractCommand.UsageError, code);
        Assert.Contains("game folder not found", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Output_path_inside_game_folder_returns_usage_error()
    {
        string gameDir = Path.Combine(Path.GetTempPath(), $"ares-game-{Guid.NewGuid():N}");
        Directory.CreateDirectory(gameDir);
        try
        {
            using StringWriter output = new();
            using StringWriter error = new();
            string insideOut = Path.Combine(gameDir, "dump.json");

            int listCode = InspectCommand.RunList(["--game", gameDir, "--keys", "keys.txt", "--out", insideOut], output, error);
            int inspectCode = InspectCommand.RunInspect(["--game", gameDir, "--keys", "keys.txt", "--packages", "a", "--out", insideOut], output, error);

            Assert.Equal(ExtractCommand.UsageError, listCode);
            Assert.Equal(ExtractCommand.UsageError, inspectCode);
            Assert.Contains("inside the game folder", error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(gameDir, recursive: true);
        }
    }

    /// <summary>Colors, 2D vectors, ids, infinite numbers and texts from a string table are printed with what they hold.</summary>
    [Fact]
    public void Values_are_printed_with_what_they_hold()
    {
        Assert.All(s_printed, item => Assert.Equal(item.Text, Printed(item.Value)));
        return;

        // None of these looks anything up.
        static string Printed(object value) => JsonSerializer.Serialize(JsonDocument.Parse(InspectCommand.Json(value, null!, null!)).RootElement);
    }
}
