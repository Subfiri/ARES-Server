using System.Reflection;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests.World;

/// <summary>
/// The static ids under which families of objects name what clients load, such as class defaults and meshes. Each family counts
/// up from a constant of its own; a client that gets one id for two objects shows the wrong one.
/// </summary>
public sealed class ExportRangesTests
{
    // The room every family has at least: 512 objects, each with its package, and two ids for either.
    private const ulong LeastRoom = 0x800;

    // Where the ids of actors that come during a raid begin, and the room each such family has at least.
    private const ulong FirstGrowing = 0x10000000;
    private const ulong GrowingRoom = 0x800000;

    /// <summary>The first ids of all families lie far enough apart that none reaches the next one's.</summary>
    [Fact]
    public void No_two_families_name_objects_with_the_same_ids()
    {
        (string Family, ulong First)[] ranges = Ranges(NetGuid.IsStatic);
        Assert.Contains(nameof(HarvesterBoxCatalog), ranges.Select(range => range.Family));
        Assert.Contains(nameof(MineBunches), ranges.Select(range => range.Family));
        Assert.Contains(nameof(GasCloudBunches), ranges.Select(range => range.Family));
        Assert.Contains(nameof(BeaconPanelCatalog), ranges.Select(range => range.Family));
        Assert.Contains(nameof(EmperorBeaconExports), ranges.Select(range => range.Family));
        Assert.Contains(nameof(LaunchTowerBoxCatalog), ranges.Select(range => range.Family));
        Assert.Contains(nameof(AreaLootValueCatalog), ranges.Select(range => range.Family));
        Assert.Contains(nameof(HuskCatalog), ranges.Select(range => range.Family));
        Assert.Contains(nameof(CrashedArcCatalog), ranges.Select(range => range.Family));
        Assert.Contains(nameof(LandedProbeCatalog), ranges.Select(range => range.Family));
        AssertApart(ranges, LeastRoom);
    }

    /// <summary>So do the first ids of the actors whose number grows during a raid, such as ARCs, mines and clouds of gas.</summary>
    [Fact]
    public void No_two_families_give_actors_that_come_during_the_raid_the_same_ids()
    {
        (string Family, ulong First)[] ranges = Ranges(id => !NetGuid.IsStatic(id) && id >= FirstGrowing);
        Assert.Contains(nameof(MineBunches), ranges.Select(range => range.Family));
        Assert.Contains(nameof(GasCloudBunches), ranges.Select(range => range.Family));
        Assert.Contains(nameof(DebrisBunches), ranges.Select(range => range.Family));
        AssertApart(ranges, GrowingRoom);
    }

    // The families' first ids that are of one kind, in order.
    private static (string Family, ulong First)[] Ranges(Func<ulong, bool> kind) =>
    [
        .. typeof(NamedExports).Assembly.GetTypes()
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(field => field.IsLiteral && field.FieldType == typeof(ulong) && field.Name.EndsWith("Guid", StringComparison.Ordinal))
            .Select(field => (Family: field.DeclaringType!.Name, First: (ulong)field.GetRawConstantValue()!))
            .Where(range => kind(range.First))
            .OrderBy(range => range.First),
    ];

    private static void AssertApart((string Family, ulong First)[] ranges, ulong room) => Assert.All(ranges.Zip(ranges.Skip(1)), pair =>
        Assert.True(pair.Second.First - pair.First.First >= room, $"{pair.First.Family} at 0x{pair.First.First:x} reaches {pair.Second.Family} at 0x{pair.Second.First:x}"));
}
