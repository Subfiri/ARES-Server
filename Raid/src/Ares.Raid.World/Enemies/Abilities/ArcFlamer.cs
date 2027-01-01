using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// An ARC's flamethrower: it fires patterns of flames at its target while the ARC is in combat (<see cref="ArcFlameControl"/>).
/// Its fire flies on every update (<see cref="ArcFlameJet"/>) and lands on whoever it touches, the target or not.
/// </summary>
/// <param name="control">What starts and stops its flames.</param>
/// <param name="jet">Its fire in the air.</param>
/// <param name="ground">What moves an ARC that does not fly; null for one that does.</param>
internal sealed class ArcFlamer(ArcFlameControl control, ArcFlameJet jet, ArcGround? ground) : IArcAbility
{
    // Fastest an ARC on the ground still rolls when it starts its flamethrower, in cm/s.
    private const double RollingStartSpeed = 80;

    /// <summary>What starts and stops its flames.</summary>
    public ArcFlameControl Control => control;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Flamethrower;

    /// <summary>Never: its fire flies on whatever its ARC does.</summary>
    public bool Idle => false;

    /// <summary>Whether the ARC keeps its place for it: while it runs, and one on the ground also stops to start it.</summary>
    public bool HoldsStill => control.Phase != ArcFirePhase.Idle || (ground is not null && control.Ready);

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <summary>Whether enough of its parts are unbroken for it to work.</summary>
    /// <param name="health">The health of the ARC's parts.</param>
    /// <returns>True when it works.</returns>
    public bool Works(IReadOnlyList<double> health) => ArcCapabilityRules.Works(control.Flame.PartIds, control.Flame.RequiredIntactness, health);

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        ArcPose pose = world.Pose(arc);
        ArcFireSituation aimed = Aimed(arc, situation, world);
        Vector3D muzzle = ArcGunnery.Muzzle(pose, control.Flame.Muzzles[0].Transform);
        double distance = aimed.TargetFeet is { } feet ? ArcRoutes.Distance(pose.Location, feet) : double.PositiveInfinity;
        if (control.Update(now, aimed, distance) is { } summary)
        {
            world.LogPattern(arc, summary);
        }

        if (control.Phase == ArcFirePhase.Idle)
        {
            jet.Lower();
        }
        else if (aimed.TargetFeet is { } target)
        {
            jet.Aim(muzzle, target with { Z = target.Z + control.Profile.AimHeight }, now);
        }

        foreach (ArcFlameTouch touch in jet.Advance(now, control.FlameId, control.FlameStartedAt, muzzle, world.Players))
        {
            control.Reached();
            world.BurnLast(new ArcFlameHit(arc, touch.Target, control.Flame, control.Profile, muzzle, touch.Entry.Point, touch.Entry.Normal));
        }

        if (control is not { Phase: ArcFirePhase.Idle, ForcePending: false, Hold: { } hold })
        {
            return;
        }

        control.Hold = null;
        world.GiveBack(arc, hold.Hold, hold.Previous);
    }

    /// <inheritdoc/>
    public void Abandon(double now, WorldArc arc, IArcSurroundings world) => control.Abandon();

    // The ARC and its target, in combat or not; a pattern the operator forced knows where its target really is.
    private ArcFireSituation Aimed(WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        ArcPerception perception = world.HeldIdle(arc) ? ArcPerception.None : world.Perception(arc).AimedAbove(control.Profile.AimHeight);
        Vector3D? feet = perception.KnownLocation;
        ulong target = perception.Target;
        if ((control.Forced || control.ForcePending) && target != 0 && world.Players.FirstOrDefault(sensed => sensed.Target == target) is { Target: not 0 } player)
        {
            (feet, target) = player.Perceivable ? (player.Location, target) : (feet, 0UL);
        }

        bool steady = ground is not null
            ? ArcRoutes.Distance(ground.Pose.Velocity, default) <= RollingStartSpeed
            : world.Tilt(arc) <= control.Profile.MaxTiltDegrees;
        return new ArcFireSituation(!situation.Dead && Works(situation.Health), situation.Dead, perception.Alertness, target, perception.TargetVisible, feet, steady);
    }
}
