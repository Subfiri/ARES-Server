using Ares.Common.Game.Content;
using Ares.Common.Game.Players;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>carrying.json</c> in a content folder, and the rules it sets.</summary>
public sealed class CarryingContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-carrying-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_rules_spawn_every_object()
    {
        CarryingRules rules = ShippedContent.Value.Carrying;

        Assert.Contains(AresContent.CarryingFile, AresContent.FileNames);
        Assert.Equal((0.2, 15000.0), (rules.LettingGoSeconds, rules.CullDistance));
        Assert.Empty(rules.LeftOut);
        Assert.True(rules.Spawns("/Game/Carry/BP_Crate.BP_Crate_C"));
        Assert.True(rules.DepotsRefill);
    }

    [Fact]
    public void Supply_depots_refill_unless_the_file_says_otherwise()
    {
        Assert.False(Changed("\"depotsRefill\": true", "\"depotsRefill\": false").Carrying.DepotsRefill);
        Assert.True(Changed("\"leftOut\": [],\n  \"depotsRefill\": true", "\"leftOut\": []").Carrying.DepotsRefill);
    }

    [Fact]
    public void An_operator_leaves_objects_out_by_the_name_of_their_blueprint()
    {
        CarryingRules rules = Changed("\"leftOut\": []", "\"leftOut\": [\"bp_crate\"]").Carrying;

        Assert.False(rules.Spawns("/Game/Carry/BP_Crate.BP_Crate_C"));
        Assert.True(rules.Spawns("/Game/Carry/BP_Crate_Rare.BP_Crate_Rare_C"));
    }

    [RealDataFact]
    public void A_name_no_object_of_the_game_has_is_refused()
    {
        ShippedContent.Value.CheckCarrying(RealGameData.Data);
        string name = CarryingRules.NameOf(RealGameData.Data.Carryables[0].Class);
        Changed("\"leftOut\": []", $"\"leftOut\": [\"{name.ToUpperInvariant()}\"]").CheckCarrying(RealGameData.Data);

        AresContent misspelt = Changed("\"leftOut\": []", $"\"leftOut\": [\"{name}\", \"{name}x\"]");
        AresContentException error = Assert.Throws<AresContentException>(() => misspelt.CheckCarrying(RealGameData.Data));
        Assert.Contains(AresContent.CarryingFile, error.Message, StringComparison.Ordinal);
        Assert.Contains($"{name}x", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"lettingGoSeconds\": 0.2", "\"lettingGoSeconds\": -1", "lettingGoSeconds")]
    [InlineData("\"lettingGoSeconds\": 0.2", "\"lettingGoSeconds\": 0.9", "lettingGoSeconds")]
    [InlineData("\"cullDistance\": 15000", "\"cullDistance\": 0", "cullDistance")]
    [InlineData("\"leftOut\": []", "\"leftOut\": [\"\"]", "leftOut")]
    [InlineData("\"leftOut\": []", "\"leftOut\": [], \"extra\": 1", "")]
    public void Rules_out_of_range_are_refused(string find, string replacement, string message)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => Changed(find, replacement));

        Assert.Contains(AresContent.CarryingFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        CarryingDocument valid = new(0.2, 1000, []);
        CarryingRules rules = ShippedContent.Value.Carrying;
        Func<string, AresContentException> invalid = message => new AresContentException(message);

        Assert.Throws<ArgumentNullException>(() => CarryingContent.Rules(null!, invalid));
        Assert.Throws<ArgumentNullException>(() => CarryingContent.Rules(valid, null!));
        Assert.Throws<ArgumentNullException>(() => CarryingContent.Check(null!, new SyntheticGameData().Build(), invalid));
        Assert.Throws<ArgumentNullException>(() => CarryingContent.Check(rules, null!, invalid));
        Assert.Throws<ArgumentNullException>(() => CarryingContent.Check(rules, new SyntheticGameData().Build(), null!));
    }

    // The shipped content with one text of carrying.json replaced.
    private AresContent Changed(string find, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.CarryingFile);
        string text = File.ReadAllText(path);
        Assert.Contains(find, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(find, replacement, StringComparison.Ordinal));
        return AresContent.Load(_directory);
    }
}
