using Ares.Structs.Game.Enemies;

namespace Ares.Structs.Tests.Game;

public sealed class ArcHealthServiceTests
{
    [Theory]
    [InlineData(true, "Part.Decorator.ID.Thruster")]
    [InlineData(true, "Part.Core", "Part.Decorator.ID.Leg.Front")]
    [InlineData(false, "Part.Decorator.ID.Thruster", "Part.Decorator.ID.Armor")]
    [InlineData(false, "Part.Decorator.ID.Legs")]
    [InlineData(false)]
    public void A_stun_shows_on_thrusters_and_legs_that_are_no_armor(bool shows, params string[] tags) =>
        Assert.Equal(shows, ArcHealthService.ShowsStun(Arcs.Shredder, Part(1, tags)));

    [Fact]
    public void A_rocketeers_stun_shows_on_the_arm_of_its_launcher_too() =>
        Assert.Equal((true, false), (ArcHealthService.ShowsStun(Arcs.Rocketeer, Part(11)), ArcHealthService.ShowsStun(Arcs.Rocketeer, Part(12))));

    private static ArcDamagePart Part(int id, params string[] tags) => new(id, "Bone", tags, default, 0, 100, false, false, false, false);
}
