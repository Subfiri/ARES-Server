using Ares.Common.Game.Content;
using Ares.Common.Game.Players;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>mines.json</c> in a content folder, and the rules it sets.</summary>
public sealed class MineContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-mines-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void An_operator_changes_the_shipped_rules()
    {
        Assert.Contains(AresContent.MinesFile, AresContent.FileNames);
        MineRules shipped = new(200, 20000, 1, false, new ArcStunRules(7, 1, 0.3), true);
        Assert.Equal(shipped, ShippedContent.Value.Mines);
        Assert.Equal(shipped with { PushesThroughWalls = true }, Changed("\"pushesThroughWalls\": false", "\"pushesThroughWalls\": true").Mines);
    }

    [Theory]
    [InlineData("\"most\": 200", "\"most\": 0", "most")]
    [InlineData("\"cullDistance\": 20000", "\"cullDistance\": 0", "cullDistance")]
    [InlineData("\"jumpSlowing\": 1", "\"jumpSlowing\": -1", "jumpSlowing")]
    [InlineData("\"arcStunSeconds\": 7", "\"arcStunSeconds\": -1", "arcStunSeconds")]
    [InlineData("\"coilArcStunSeconds\": 1", "\"coilArcStunSeconds\": -1", "coilArcStunSeconds")]
    [InlineData("\"arcStunThrust\": 0.3", "\"arcStunThrust\": 1.5", "arcStunThrust")]
    [InlineData("\"jumpSlowing\": 1", "\"jumpSlowing\": 1, \"extra\": 1", "")]
    public void Rules_out_of_range_are_refused(string find, string replacement, string message)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => Changed(find, replacement));

        Assert.Contains(AresContent.MinesFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_document_or_invalid_callback_is_refused()
    {
        MineDocument valid = new(1, 100, 1, false, 1, 0.5, 0.5, false);
        Assert.Throws<ArgumentNullException>(() => MineContent.Rules(null!, message => new AresContentException(message)));
        Assert.Throws<ArgumentNullException>(() => MineContent.Rules(valid, null!));
    }

    // The shipped content with one text of mines.json replaced.
    private AresContent Changed(string find, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.MinesFile);
        string text = File.ReadAllText(path);
        Assert.Contains(find, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(find, replacement, StringComparison.Ordinal));
        return AresContent.Load(_directory);
    }
}
