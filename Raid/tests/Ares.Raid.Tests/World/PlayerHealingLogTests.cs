using Ares.Raid.World.Players;

namespace Ares.Raid.Tests.World;

/// <summary>Focused unit tests for <see cref="PlayerHealingLog"/>.</summary>
public sealed class PlayerHealingLogTests
{
    [Fact]
    public void Event_name_matches_expected_log_key()
    {
        Assert.Equal("raid_player_heal", PlayerHealingLog.EventName);
    }

    [Fact]
    public void New_log_starts_empty()
    {
        PlayerHealingLog log = new();

        Assert.Empty(log.Events);
    }

    [Fact]
    public void Add_records_entries_oldest_first_including_duplicates()
    {
        PlayerHealingLog log = new();

        log.Add("first");
        log.Add("second");
        log.Add("first");

        Assert.Equal(["first", "second", "first"], log.Events);
    }

    [Fact]
    public void Separate_logs_do_not_share_events()
    {
        PlayerHealingLog first = new();
        PlayerHealingLog second = new();

        first.Add("heal-a");
        second.Add("heal-b");

        Assert.Equal(["heal-a"], first.Events);
        Assert.Equal(["heal-b"], second.Events);
    }
}
