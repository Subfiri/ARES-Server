using Ares.Common.Archives;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Status;
using Ares.Structs.Backend.Matchmaking;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="RaidScenarios"/>, <see cref="PublicStatus"/>,
/// and <see cref="ArchiveKeysEndpoint"/> input and boundary guards.
/// </summary>
public sealed class ScenariosStatusAndKeysGuardTests
{
    private static RaidScenario MakeScenario(string name, int maxSquadSize = 3) => new(
        new MatchmakingScenario(
            name,
            new ScenarioParameters(ScenarioNames.RaidGameMode, name, 0, 0, maxSquadSize, new UnknownFeatureFlags()),
            new ScenarioUiSettings(Visible: true, Disabled: false, Active: true, [], []),
            new ScenarioGameSettings(100, new MapConditions(IsOptIn: false, []))),
        "World_" + name,
        ["Day"]);

    [Fact]
    public void RaidScenarios_rejects_null_duplicate_and_blank_inputs()
    {
        Assert.Throws<ArgumentNullException>(() => new RaidScenarios(null!));
        Assert.Throws<ArgumentNullException>(() => new RaidScenarios([null!]));
        Assert.Throws<ArgumentException>(() => new RaidScenarios([MakeScenario("dam"), MakeScenario("dam")]));

        RaidScenarios scenarios = new([MakeScenario("dam", maxSquadSize: 0)]);
        Assert.Equal(1, scenarios.LargestSquad);
        Assert.Null(scenarios.Find(null));
        Assert.Null(scenarios.Find("   "));
        Assert.NotNull(scenarios.Find("dam"));
        Assert.Throws<ArgumentException>(() => scenarios.RequireLighting("   "));
        Assert.Throws<ArgumentNullException>(() => scenarios.WithoutMap(null!));
    }

    [Fact]
    public void PublicStatus_Current_rejects_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => PublicStatus.Current(null!, null!));
    }

    [Fact]
    public void ArchiveKeysEndpoint_ToDocument_rejects_null_and_formats_keys()
    {
        ArchiveKeys keys = ArchiveKeys.Parse(ArchiveKeysTests.DummyFile);

        Assert.Throws<ArgumentNullException>(() => ArchiveKeysEndpoint.ToDocument(null!, "1.0"));
        Assert.Throws<ArgumentNullException>(() => keys.ToDocument(null!));

        ArchiveKeysDocument doc = keys.ToDocument("1.2.3");
        Assert.Equal("1.2.3", doc.GameBuild);
        Assert.Equal(Convert.ToHexString(keys.PakKey), doc.PakKey);
        Assert.Equal(keys.ContainerKey.Count, doc.ContainerKey.Count);
    }
}
