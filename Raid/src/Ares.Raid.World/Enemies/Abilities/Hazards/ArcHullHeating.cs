using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>
/// The hull of an ARC that heats up under whoever stands on it: after a few seconds it burns everyone on it for a while, then
/// it cools down. The ARC feels them too, which makes it take off.
/// </summary>
/// <param name="hull">The hull (game data).</param>
/// <param name="ground">How the ARC is moved.</param>
internal sealed class ArcHullHeating(ArcHotHull hull, ArcFloating ground) : IArcAbility
{
    private double _since;
    private double _burnsAt;

    /// <summary>How hot it is.</summary>
    public ArcHullState Heat { get; private set; }

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Hazard;

    /// <inheritdoc/>
    public bool Idle => Heat == ArcHullState.Inactive;

    /// <inheritdoc/>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead)
        {
            Heat = ArcHullState.Inactive;
            return;
        }

        ArcPose pose = world.Pose(arc);
        bool touched = world.Players.Any(player => IsOn(player, pose));
        if (touched)
        {
            ground.Touch(now);
        }

        double spent = now - _since;
        switch (Heat)
        {
            case ArcHullState.Inactive when touched:
                Enter(now, ArcHullState.BuildingUp);
                break;
            case ArcHullState.BuildingUp when spent >= hull.BuildUpSeconds:
                Enter(now, ArcHullState.Active);
                _burnsAt = now;
                break;
            case ArcHullState.Active when spent >= hull.ActiveSeconds:
                Enter(now, ArcHullState.CoolingDown);
                break;
            case ArcHullState.CoolingDown when spent >= hull.CooldownSeconds:
                Enter(now, ArcHullState.Inactive);
                break;
        }

        if (Heat != ArcHullState.Active || now < _burnsAt)
        {
            return;
        }

        _burnsAt = now + hull.TickSeconds;
        foreach (ArcSensedPlayer player in touched ? world.Players.Where(player => IsOn(player, pose)) : [])
        {
            world.Land(new ArcBurnLanding(arc, player.Target, hull.BurningEffect, pose.Location, player.Location));
        }
    }

    private void Enter(double now, ArcHullState heat) => (Heat, _since) = (heat, now);

    // Whether a player stands on it: on something that can move, near enough to its middle and not below it. Which of its parts
    // that is, clients do not say.
    private bool IsOn(ArcSensedPlayer player, ArcPose pose)
    {
        if (!player.OnMovingObject || player.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno))
        {
            return false;
        }

        Double3 way = Double3.From(player.Location) - (Double3.From(pose.Location) + (ArcHoverMath.Up * hull.MiddleHeight));
        return way.Length() <= hull.Reach && way.Z >= -hull.MiddleHeight;
    }
}
