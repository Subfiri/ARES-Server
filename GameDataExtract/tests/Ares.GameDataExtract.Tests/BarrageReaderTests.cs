using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Tests;

/// <summary>Which abilities with several targets are read as a barrage. The values of the one there is are checked on the real data.</summary>
public sealed class BarrageReaderTests
{
    private const string Ability = "/Game/GA_Barrage.GA_Barrage_C";

    private static readonly Dictionary<string, object> s_values = new(StringComparer.Ordinal) { ["AimMode"] = (byte)3, ["bRecentreAfterLastShot"] = false };

    private static readonly Dictionary<string, object> s_grid = new(StringComparer.Ordinal)
    {
        ["TargetingType"] = (byte)1,
        ["GridAnchorMode"] = (byte)2,
        ["GridFireOrder"] = (byte)1,
    };

    [Fact]
    public void One_that_covers_the_ground_around_most_players_row_by_row_is_read() => BarrageReader.Check(Ability, Bag(s_values), Bag(s_grid));

    [Theory]
    [InlineData("AimMode", 0)]
    [InlineData("AimMode", null)]
    [InlineData("bRecentreAfterLastShot", true)]
    [InlineData("bRecentreAfterLastShot", null)]
    [InlineData("bRandomizeMuzzleSpeed", true)]
    [InlineData("bStartWithNoCollision", true)]
    [InlineData("bSimulatePhysicsForVelocity", true)]
    public void One_whose_gun_or_shells_work_in_another_way_is_not(string member, object? value) =>
        Assert.Contains(Ability, Assert.Throws<UnsupportedCapabilityException>(() => BarrageReader.Check(Ability, Bag(s_values, member, value), Bag(s_grid))).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("TargetingType", 0)]
    [InlineData("GridAnchorMode", 1)]
    [InlineData("GridFireOrder", null)]
    public void One_that_finds_its_places_in_another_way_is_not(string member, object? value) =>
        Assert.Contains(Ability, Assert.Throws<UnsupportedCapabilityException>(() => BarrageReader.Check(Ability, Bag(s_values), Bag(s_grid, member, value))).Message, StringComparison.Ordinal);

    private static PropertyBag Bag(Dictionary<string, object> members) => new(new StructSchema("Test", []), members);

    // The members with another value of one, or without it.
    private static PropertyBag Bag(Dictionary<string, object> members, string member, object? value)
    {
        Dictionary<string, object> changed = new(members, StringComparer.Ordinal);
        changed.Remove(member);
        if (value is not null)
        {
            changed[member] = value is int number ? (byte)number : value;
        }

        return Bag(changed);
    }
}
