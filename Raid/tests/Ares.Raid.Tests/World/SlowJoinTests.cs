using Ares.Common.Testing;
using Ares.Raid.World.Players;

namespace Ares.Raid.Tests.World;

/// <summary>Clients that take long to load a real map: they have all its levels before they hear of the first object in them.</summary>
public sealed class SlowJoinTests
{
    private const double Tick = 1.0 / 30;

    // Ticks the client answers nothing for: 5 seconds, as a slow one did.
    private const int StalledTicks = 150;

    // Bunches that may wait on the control channel, whose queue ends at 255: what players do meanwhile needs some of it too.
    private const int MostWaiting = 200;

    // The condition that adds the most to a map: wrecks with many parts, and the ship.
    private const string Fullest = "Frigate";

    /// <summary>The extracted maps, each without a condition and with the fullest one; one empty name, which every test skips, without real game data.</summary>
    public static TheoryData<string, string?> Maps => RealGameData.IsConfigured
        ? [.. RealGameData.Data.Maps.SelectMany(map => (IEnumerable<(string, string?)>)[(map.WorldName, null), (map.WorldName, Fullest)])]
        : [("", null)];

    [Theory]
    [MemberData(nameof(Maps))]
    public void A_client_that_stalls_with_every_level_loaded_stays_in_the_raid_and_gets_the_map(string name, string? condition)
    {
        ScriptedPlayer session = new(gameData: RealMaps.Game(name), condition: condition is null ? null : RealGameData.Data.MapConditions[condition]) { HoldAcknowledgements = true };
        AdvanceTo(session, DeliveryPhase.WorldOpensPending);
        foreach (string[] levels in session.Raid.LevelPackages.Order(StringComparer.Ordinal).Chunk(4))
        {
            session.ReportVisible([.. levels.Select(level => (level, true, false))]);
        }

        AdvanceTo(session, DeliveryPhase.PlayerOpensReady);
        int before = session.Io.Sender.NextSequence(0);
        double now = 1;
        for (int tick = 0; tick < StalledTicks; tick++)
        {
            session.Channels.Service(session.Io, now += Tick);
        }

        Assert.InRange(session.Io.Sender.NextSequence(0) - before, 1, MostWaiting);

        // It answers again.
        session.HoldAcknowledgements = false;
        for (int tick = 0; tick < StalledTicks; tick++)
        {
            session.Service(now += Tick);
        }

        // Not every map has wrecks.
        if (session.Raid.Husks is { } husks)
        {
            Assert.StartsWith($"ready={Enumerable.Range(0, husks.Count).Count(husks.Present)} ", session.Channels.Husks, StringComparison.Ordinal);
        }
    }

    private static void AdvanceTo(ScriptedPlayer session, DeliveryPhase phase)
    {
        for (int step = 0; step < 2000 && session.Channels.Phase < phase; step++)
        {
            session.Flush("join");
            session.AcknowledgeSent();
        }

        Assert.True(session.Channels.Phase >= phase);
    }
}
