using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <content>Lures: when an ARC goes for one, and when for a raider beside it.</content>
public sealed partial class ArcAwarenessTests
{
    private const ulong Lure = 50;
    private const int Self = 3;

    private static readonly Vector3D s_beforeIt = new(1000, 0, 0);

    [Fact]
    public void A_lure_it_sees_takes_it_from_a_raider_even_one_who_hits_it()
    {
        ArcAwareness wasp = new(Profile);
        Watch(wasp, _ => Still(s_beforeIt), 7);
        Assert.Equal((Player, ArcAiState.Combat), (wasp.Target, wasp.Alertness));

        Vector3D place = new(1800, 300, 0);
        wasp.Lures = [new ArcLure(Lure, place, 5000)];
        Watch(wasp, _ => Still(s_beforeIt), 1, start: 7);
        Assert.Equal((Lure, ArcAiState.Combat), (wasp.Target, wasp.Alertness));
        Assert.Equal((true, place, true), (wasp.Perception.TargetVisible, wasp.Perception.TargetLocation!.Value, wasp.Perception.IsPoint));
        Assert.Null(wasp.Share(8));

        wasp.Provoke(Player, s_beforeIt, s_wasp, 8.05);
        Assert.Equal(Lure, wasp.Target);
    }

    [Fact]
    public void A_lure_out_of_sight_takes_it_only_from_a_raider_it_has_lost()
    {
        ArcAwareness wasp = new(Profile) { Lures = [new ArcLure(Lure, new Vector3D(3000, 0, 0), 5000)] };
        SightLines lines = new(Wall(), null);
        Watch(wasp, _ => Still(s_beforeIt), 7, lines);
        Assert.Equal(Player, wasp.Target);

        Watch(wasp, _ => Still(s_beforeIt with { X = 2000 }), 2, lines, start: 7);
        Assert.Equal(Player, wasp.Target);
        Watch(wasp, _ => Still(s_beforeIt with { X = 2000 }), 2, lines, start: 9);
        Assert.Equal((Lure, false), (wasp.Target, wasp.Perception.TargetVisible));

        wasp.Provoke(Player, s_beforeIt, s_wasp, 11.05);
        Assert.Equal(Player, wasp.Target);
    }

    [Fact]
    public void A_lure_out_of_sight_does_not_make_it_waver_between_two_raiders()
    {
        const ulong Behind = 60;
        Vector3D hidden = new(1900, 0, 0);
        ArcAwareness wasp = new(Profile);
        ArcSensedPlayer[] both = [Still(s_beforeIt) with { Target = Behind }, Still(new Vector3D(0, 2000, 0))];
        foreach (ArcSensedPlayer player in both)
        {
            wasp.Provoke(player.Target, player.Location, s_wasp, 0);
        }

        // The farther one keeps hitting it, the nearer one is out of its sight, and so is the lure.
        SightLines lines = new(Wall(), null);
        both[0] = both[0] with { Location = hidden };
        wasp.Lures = [new ArcLure(Lure, new Vector3D(3000, 0, 0), 5000)];
        HashSet<ulong> targets = [];
        for (double now = 0.1; now < 8; now += 0.1)
        {
            wasp.Provoke(Player, both[1].Location, s_wasp, now);
            wasp.Look(s_wasp, both, lines, now);
            if (now > 4)
            {
                _ = targets.Add(wasp.Target);
            }
        }

        Assert.Equal([Player], targets);
    }

    [Fact]
    public void It_sees_a_lure_right_below_a_ceiling()
    {
        Vector3D place = new(1500, 0, 0);
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Ceiling.SM_Ceiling", boxes: [SyntheticMaps.Box(new Vector3(300, 300, 50))])), cell,
            SyntheticMaps.At(1500, 0, 60), CollisionChannelMask.Of(GameCollisionChannels.AiVisibility));
        SightLines lines = new(new CollisionWorld(builder.Build()), null);
        ArcAwareness wasp = new(Profile) { Lures = [new ArcLure(Lure, place, 5000)] };
        wasp.Look(s_wasp with { Location = new Vector3D(0, 0, -200) }, [], lines, 0);
        Assert.Equal((Lure, true), (wasp.Target, wasp.Perception.TargetVisible));
    }

    [Fact]
    public void A_standing_arc_turns_its_gun_to_a_lure_itself()
    {
        ArcStanding turret = new(new ArcStandingProfile(50, 100, 100, 90, 90, 90, 90, 1), null, default, default, null, null);
        Vector3D place = new(600, 0, 0);
        double now = 0;
        ArcPerception raider = new(ArcAiState.Combat, Player, place, true, place, 0, null, false);
        Assert.Equal(0, Pitch(raider), 1e-3);
        Assert.Equal(Math.Atan2(-100, 600), Pitch(raider with { IsPoint = true }), 1e-3);
        return;

        // Once it had time to turn there.
        double Pitch(ArcPerception perception)
        {
            for (int look = 0; look < 100; look++)
            {
                now += Look;
                turret.Advance(now, perception, false);
            }

            return turret.GunPose.Pitch;
        }
    }

    [Fact]
    public void A_lure_out_of_reach_or_gone_leaves_it_alone()
    {
        List<ArcAlertnessChange> changes = [];
        ArcAwareness wasp = new(Profile) { Lures = [new ArcLure(Lure, new Vector3D(5100, 0, 500), 5000)], Changed = changes.Add };
        wasp.Look(s_wasp, [], null, 1);
        Assert.Equal((0UL, ArcAiState.Idle), (wasp.Target, wasp.Alertness));

        wasp.Lures = [new ArcLure(Lure, new Vector3D(-4900, 0, 500), 5000)];
        wasp.Look(s_wasp, [], null, 1.1);
        Assert.Equal((Lure, ArcAiState.Combat, false), (wasp.Target, wasp.Alertness, wasp.Perception.TargetVisible));
        Assert.Equal("lure", Assert.Single(changes).Cause.Name);

        wasp.Lures = [];
        wasp.Look(s_wasp, [], null, 1.2);
        Assert.Equal((0UL, ArcAiState.Idle), (wasp.Target, wasp.Alertness));
    }

    [Fact]
    public void A_lure_that_sticks_to_it_comes_after_everybody_else()
    {
        ArcLure on = new(Lure, s_wasp.Location, 5000) { Holder = Self };
        ArcAwareness wasp = new(Profile) { Index = Self, Lures = [on] };
        wasp.Look(s_wasp, [], null, 0);
        Assert.Equal(Lure, wasp.Target);
        Watch(wasp, _ => Still(s_beforeIt), 7);
        Assert.Equal(Player, wasp.Target);

        // For any other ARC it is a lure like one on the ground.
        ArcAwareness other = new(Profile) { Index = Self + 1, Lures = [on with { Location = s_beforeIt }] };
        Watch(other, _ => Still(s_beforeIt), 7);
        Assert.Equal(Lure, other.Target);
    }

    [Fact]
    public void Guns_aim_at_a_lure_itself_and_above_the_feet_of_a_raider()
    {
        ArcPerception raider = new(ArcAiState.Combat, Player, s_beforeIt, true, s_beforeIt, 0, null, false);
        Assert.Equal(raider, raider.AimedAbove(90));
        ArcPerception lure = (raider with { IsPoint = true }).AimedAbove(90);
        Assert.Equal((s_beforeIt with { Z = -90 }, s_beforeIt with { Z = -90 }), (lure.TargetLocation!.Value, lure.LastKnownLocation!.Value));
    }
}
