using System.Collections.Frozen;
using Ares.Common.Game.Content;
using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

/// <summary><c>visibility-blockers.json</c> and the ARC files' pathing in a content folder.</summary>
public sealed class AwarenessContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-awareness-content-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_blocker_s_radius_is_its_tag_s_or_the_default()
    {
        VisibilityBlockerRadii radii = new(100, new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["Sphere.Small"] = 50 }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
        const string Root = GameNames.SocketTags.AiVisibilityBlocker;
        Assert.Equal(50, radii.RadiusOf(Root + ".Sphere.Small"));
        Assert.Equal(50, radii.RadiusOf(Root.ToUpperInvariant() + ".SPHERE.small"));
        Assert.Equal(100, radii.RadiusOf(Root + ".Sphere.Large"));
        Assert.Equal("Bush_01_A", VisibilityBlockerRadii.KeyOf(Root + ".Bush_01_A"));
        Assert.Equal("Other.Tag", VisibilityBlockerRadii.KeyOf("Other.Tag"));
    }

    [Fact]
    public void Empty_radii_map_falls_back_to_default_radius_for_any_tag()
    {
        VisibilityBlockerRadii radii = new(75, new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(75, radii.RadiusOf(GameNames.SocketTags.AiVisibilityBlocker + ".Bush_01_A"));
        Assert.Equal(75, radii.RadiusOf("Other.Tag"));
    }

    [Fact]
    public void The_shipped_blocker_sizes_and_pathing_load_and_bad_values_are_refused()
    {
        Assert.Contains(AresContent.VisibilityBlockersFile, AresContent.FileNames);
        VisibilityBlockerRadii shipped = ShippedContent.Value.VisibilityBlockers(SyntheticGameData.Create());
        Assert.Equal(100, shipped.DefaultRadius);
        Assert.Equal(50, shipped.RadiusOf(GameNames.SocketTags.AiVisibilityBlocker + ".Sphere.Small"));
        ArcPathingProfile pathing = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Flight!.Pathing;
        Assert.True(pathing.MaxExpansions > pathing.ExpansionsPerStep);

        ShippedContent.CopyTo(_directory);
        string blockers = Path.Combine(_directory, AresContent.VisibilityBlockersFile);
        string text = File.ReadAllText(blockers);
        File.WriteAllText(blockers, text.Replace("\"Sphere.Small\": 50", "\"Sphere.Small\": -50", StringComparison.Ordinal));
        Assert.Contains("Sphere.Small", Assert.Throws<AresContentException>(() => AresContent.Load(_directory).VisibilityBlockers(SyntheticGameData.Create())).Message,
            StringComparison.Ordinal);
        File.WriteAllText(blockers, text.Replace("\"defaultRadius\": 100", "\"defaultRadius\": 0", StringComparison.Ordinal));
        Assert.Contains("defaultRadius", Assert.Throws<AresContentException>(() => AresContent.Load(_directory).VisibilityBlockers(SyntheticGameData.Create())).Message,
            StringComparison.Ordinal);
        File.WriteAllText(blockers, text);

        string movement = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string movementText = File.ReadAllText(movement);
        File.WriteAllText(movement, movementText.Replace("\"heuristicWeight\": 1.2", "\"heuristicWeight\": 0.5", StringComparison.Ordinal));
        Assert.Contains("heuristicWeight", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(movement, movementText.Replace("\"blockerCost\": 10", "\"blockerCost\": 0.5", StringComparison.Ordinal));
        Assert.Contains("blockerCost", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(movement, movementText.Replace("\"blockerMargin\": 40", "\"blockerMargin\": -1", StringComparison.Ordinal));
        Assert.Contains("blockerMargin", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [RealDataFact]
    public void Every_shipped_blocker_size_names_a_tag_of_the_dam_and_a_misspelt_one_is_refused()
    {
        VisibilityBlockerRadii shipped = ShippedContent.Value.VisibilityBlockers(RealGameData.Data);
        Assert.All(shipped.Radii.Keys, key => Assert.Contains(RealGameData.Dam.VisibilityBlockers.Tags,
            tag => VisibilityBlockerRadii.KeyOf(tag).Equals(key, StringComparison.OrdinalIgnoreCase)));

        ShippedContent.CopyTo(_directory);
        string blockers = Path.Combine(_directory, AresContent.VisibilityBlockersFile);
        File.WriteAllText(blockers, File.ReadAllText(blockers).Replace("\"Bush_01_A\"", "\"Bush_01_Z\"", StringComparison.Ordinal));
        Assert.Contains("Bush_01_Z", Assert.Throws<AresContentException>(() => AresContent.Load(_directory).VisibilityBlockers(RealGameData.Data)).Message,
            StringComparison.Ordinal);
    }
}
