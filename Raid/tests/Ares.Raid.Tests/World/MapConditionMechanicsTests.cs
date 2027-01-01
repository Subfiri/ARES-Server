using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Mechanics added for active map conditions: EM Storm ARC stun and Hurricane reduced ARC awareness.</summary>
public sealed class MapConditionMechanicsTests
{
    private const ulong Player = 7;
    private const double Reduced = 0.5;
    private static readonly ArcPose s_wasp = new(new Vector3D(0, 0, 500), default, 0, 0, true);

    [Fact]
    public void Storm_wind_reports_when_it_is_strong_or_calm()
    {
        WindExposure exposure = new(
            [
                new FloatCurveKey(0, 1, CurveInterpolation.Linear, 0, 0),
                new FloatCurveKey(10, 0, CurveInterpolation.Linear, 0, 0),
                new FloatCurveKey(20, 1, CurveInterpolation.Linear, 0, 0),
            ],
            0,
            0);
        StormWind wind = new(exposure, new IndoorSpaces([], []), 12345);

        Assert.True(wind.StrongAt(0));
        Assert.False(wind.StrongAt(10));
        Assert.True(wind.StrongAt(20));
    }

    [Fact]
    public void Strong_wind_reduces_arc_sight_detection_and_instant_radius()
    {
        ArcAwarenessProfile profile = ArcAiStates.Wasp;
        double instantDistance = profile.Sight.InstantRadius * 0.8;
        Vector3D playerAt = new(instantDistance, 0, 500);
        ArcSensedPlayer player = new(Player, playerAt, default, CharacterStance.Stand, false, LocoMode.Still, null);

        ArcAwareness calm = new(profile);
        calm.Look(s_wasp, [player], null, 1.0);
        Assert.Equal(ArcAiState.Combat, calm.Alertness);

        ArcAwareness windy = new(profile);
        windy.Look(s_wasp, [player], null, 1.0, Reduced);
        Assert.NotEqual(ArcAiState.Combat, windy.Alertness);
    }

    [Fact]
    public void Strong_wind_reduces_arc_footstep_and_world_noise_hearing()
    {
        ArcAwarenessProfile profile = ArcAiStates.Wasp;
        double sprintRange = profile.Hearing.SprintRange;
        Vector3D behind = new(-(sprintRange * 0.75), 0, 500);
        ArcSensedPlayer sprinter = new(Player, behind, new Vector3D(650, 0, 0), CharacterStance.Stand, false, LocoMode.Sprinting, null);

        ArcAwareness calm = new(profile);
        calm.Look(s_wasp, [sprinter], null, 1.0);
        Assert.True(calm.Awareness > 0);

        ArcAwareness windy = new(profile);
        windy.Look(s_wasp, [sprinter], null, 1.0, hearingScale: Reduced);
        Assert.Equal(0, windy.Awareness);

        double worldRange = profile.Hearing.WorldNoises.Of(ArcWorldNoise.DoorBreach);
        Vector3D noiseAt = new(worldRange * 0.75, 0, 500);
        ArcAwareness calmWorld = new(profile);
        calmWorld.HearWorld(ArcWorldNoise.DoorBreach, noiseAt, s_wasp, 1.0);
        Assert.Equal(ArcAiState.Alert, calmWorld.Alertness);

        ArcAwareness windyWorld = new(profile);
        windyWorld.HearWorld(ArcWorldNoise.DoorBreach, noiseAt, s_wasp, 1.0, Reduced);
        Assert.Equal(ArcAiState.Idle, windyWorld.Alertness);
    }

    [Fact]
    public void Lightning_strike_stuns_nearby_arcs_and_leaves_far_arcs_alone()
    {
        WorldArcs arcs = new ArcYard().Build();
        WorldArc near = arcs.Spawn(Arcs.Wasp, new Vector3D(200, 0, 100), default)!;
        WorldArc far = arcs.Spawn(Arcs.Wasp, new Vector3D(1000, 0, 100), default)!;
        ArcStunRules stun = new(7, 1, 0.3);

        RoundLightning.StunArcs(arcs, stun, new Vector3D(0, 0, 100), 400, true, 5.0);

        Assert.True(arcs.IsStunned(near));
        Assert.False(arcs.IsStunned(far));
    }

    [Fact]
    public void World_arcs_hearing_scale_reduces_gunshot_hearing_range()
    {
        double gunRange = ArcAiStates.Wasp.Hearing.GunshotRange;
        Vector3D shotAt = new(gunRange * 0.75, 0, 500);

        WorldArcs calm = new ArcYard { Moves = false }.Build();
        WorldArc calmArc = calm.Spawn(Arcs.Wasp, new Vector3D(0, 0, 500), default)!;
        calm.HearShot(Player, shotAt, 1.0, 1.0);
        Assert.Equal(shotAt, calm.Perception(calmArc).Stimulus);

        WorldArcs windy = new ArcYard { Moves = false, HearingScale = _ => Reduced }.Build();
        WorldArc windyArc = windy.Spawn(Arcs.Wasp, new Vector3D(0, 0, 500), default)!;
        windy.HearShot(Player, shotAt, 1.0, 1.0);
        Assert.Null(windy.Perception(windyArc).Stimulus);
    }
}
