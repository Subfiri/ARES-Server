using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The Comet Igniter, whose missile goes straight down and explodes on whatever is there.</summary>
public sealed class CometIgniterTests
{
    private const double Step = 0.05;

    [RealDataFact]
    public void Its_missile_goes_straight_down_and_explodes_on_the_ground()
    {
        ThrowableDefinition? igniter = TestGameData.Data.Items.ThrowablesByTechnicalName.GetValueOrDefault(ThrownItems.CometIgniter.TechnicalName);
        Assert.SkipWhen(igniter?.Missiles?.Flight is null, "The game data was extracted before it held how the missile flies.");
        ScriptedPlayer session = RaiderFireTests.OnFloor(null, out double at);
        RaidWorld raid = session.Raid;
        Vector3D spawn = session.Member.Spawn.Location;
        RoundShooter thrower = new(42, (uint)session.Player.Pawn, session.Player.AiTarget, spawn, false);
        RaidGrenade thrown = raid.Grenades.Throw(thrower, igniter, new Vector3D(spawn.X + 150, spawn.Y, spawn.Z + 800), new Vector3D(0, 0, 1), raid.Radius(igniter), raid.WorldSeconds(at));
        double start = at;
        Until(() => thrown.Detonated, 2);
        Assert.InRange(at - start, 0.8, 0.9);
        ThrownMissile missile = Assert.Single(raid.ThrownMissiles.All);
        Vector3D left = missile.Location;
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth);
        Until(() => missile.EndedAt is not null, 2);
        Until(() => false, 1);

        Assert.Equal((ThrownMissileEnding.Exploded, left.X, left.Y), (missile.Ending, missile.Location.X, missile.Location.Y));
        Assert.InRange(missile.Location.Z, spawn.Z - 1, spawn.Z + 1);
        Assert.False(session.Member.Vitals.IsFullHealth);
        int item = Assert.Single(session.Sent, bunch => bunch.Opened && raid.Channels.Grenades.Contains(bunch.Channel)).Channel;
        Assert.Single(session.Sent, bunch => Is(bunch, raid.GrenadeBunches.SearchBunch(thrown, item)!));
        int channel = Assert.Single(session.Sent, bunch => bunch.Opened && raid.Channels.ThrownMissiles.Contains(bunch.Channel)).Channel;
        Assert.Single(session.Sent, bunch => Is(bunch, raid.ThrownMissileBunches.HitBunch(missile, channel)));
        Assert.Single(session.Sent, bunch => bunch.Channel == channel && bunch.CloseReason is not null);
        return;

        void Until(Func<bool> done, double seconds)
        {
            for (double until = at + seconds; at < until && !done();)
            {
                session.Service(at += Step);
            }
        }
    }

    private static bool Is(ChannelBunch bunch, ChannelBunch expected) => bunch.Channel == expected.Channel && bunch.Payload.AsSpan().SequenceEqual(expected.Payload);
}
