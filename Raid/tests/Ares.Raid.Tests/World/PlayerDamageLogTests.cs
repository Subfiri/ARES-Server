using Ares.Common.Game.Experience;
using Ares.Common.Game.Players;
using Ares.Raid.World.Players;

namespace Ares.Raid.Tests.World;

public sealed class PlayerDamageLogTests
{
    [Fact]
    public void EventName_matches_expected_log_identifier() =>
        Assert.Equal("raid_player_damage", PlayerDamageLog.EventName);

    [Fact]
    public void Constructor_rejects_null_experience() =>
        Assert.Throws<ArgumentNullException>(() => new PlayerDamageLog(null!));

    [Fact]
    public void Events_starts_empty_for_new_log()
    {
        PlayerDamageLog log = new(Experience());
        Assert.Empty(log.Events);
    }

    [Fact]
    public void Apply_rejects_null_arguments()
    {
        PlayerDamageLog log = new(Experience());
        PlayerHit hit = new([], null);
        PlayerHitSource source = new(0, null, null, default, default, default, default);

        Assert.Throws<ArgumentNullException>(() => log.Apply(null!, hit, "arc", source));
        Assert.Throws<ArgumentNullException>(() => log.Apply(null!, null!, "arc", source));
        Assert.Throws<ArgumentNullException>(() => log.Apply(null!, hit, null!, source));
        Assert.Throws<ArgumentNullException>(() => log.Apply(null!, hit, "arc", null!));
    }

    private static RaidExperience Experience()
    {
        ExperienceRules rules = new(
            new ExperienceLevels([0]),
            SurvivalPerSecond: 0,
            ExtractionBonus: 0,
            new RaiderExperience(0, 0, 0, 0),
            new Dictionary<string, ArcExperience>(),
            new Dictionary<string, InteractionExperience>());
        return new RaidExperience(rules, _ => null, () => 0);
    }
}
