using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The stomp of a giant. It raises the foot nearest its target, of those it may stomp with, follows the target with it for a
/// while and brings it down, which hurts everyone around the foot. It then stands a while before the foot steps on. It
/// starts none at a place the leg has no room over.
/// </summary>
/// <param name="blow">What the foot does (game data).</param>
/// <param name="stomp">How it stomps (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="profile">When it starts.</param>
/// <param name="stride">The legs.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcStomping(ArcExplosion blow, ArcStomp stomp, ArcAbility ability, ArcStompProfile profile, IArcStomper stride, ArcCapabilitySequence sequence, ArcFireLog log) : IArcAttack
{
    // Name of the log line of each stomp of an ARC, once the foot is down.
    private const string EventName = "raid_arc_stomp";

    private readonly ArcAbilityRun _run = new(ability, blow.WindUpSeconds, blow.WindDownSeconds, sequence, log, blow.ReadySeconds);

    // The legs it stomps with, as indices in the stride's.
    private readonly int[] _legs = [.. Enumerable.Range(0, stride.Legs.Count).Where(leg => stomp.LegPartIds.Contains(stride.Legs[leg].LowerPartId))];

    // The leg that stomps, at whom, since when, and when its foot came down; no time while it is on its way.
    private int? _leg;
    private ulong _target;
    private double _raisedAt = double.NegativeInfinity;
    private double? _downAt;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Stomp;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <inheritdoc/>
    public bool HoldsStill => _run.Busy;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public ArcAttackState? StateOf(int capabilityId, IReadOnlyList<double> health) =>
        capabilityId != ability.CapabilityId ? null : ArcExplosionRules.Works(blow, health) ? _run.Attack : ArcAttackState.Unusable;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        // It cannot go on once the leg is gone.
        if (situation.Dead || !ArcExplosionRules.Works(blow, situation.Health) || (_leg is { } raised && !stride.Swings(raised) && !stride.Stands(raised)))
        {
            LetGo();
            _run.Halt(now);
            return;
        }

        if (_run.Idle)
        {
            bool due = situation.Choice is { } choice ? choice.CapabilityId == ability.CapabilityId
                : now - (_downAt ?? _raisedAt) >= profile.AgainSeconds && now - situation.SensedAt <= profile.SensedSeconds;
            if (!situation.Held && due && Aim(situation) is not null)
            {
                _run.Start(now, situation.Target, situation.TargetLocation ?? situation.Location);
            }

            return;
        }

        if (_run.Update(now, over: _leg is null || (_downAt is { } down && now - down >= stomp.RecoverySeconds)))
        {
            Raise(now, situation);
            return;
        }

        if (_run.WindsDown)
        {
            LetGo();
            return;
        }

        if (_leg is not { } leg || _downAt is not null)
        {
            return;
        }

        if (stride.Stands(leg))
        {
            _downAt = now;
            Land(now, arc, leg, world);
        }
        else if (now - _raisedAt <= stomp.FollowSeconds && situation.Target == _target && situation.TargetLocation is { } place && stride.StompAt(leg, Double3.From(place)) is { } ground)
        {
            stride.Redirect(leg, ground);
        }
    }

    // The foot nearest its target and where it would come down; null when there is none, or it does not get there.
    private (int Leg, ArcFooting Ground)? Aim(ArcSituation situation)
    {
        if (situation.Target == 0 || situation.TargetLocation is not { } target)
        {
            return null;
        }

        Double3 place = Double3.From(target);
        (int Leg, double Distance) nearest = (-1, situation.Choice is null ? profile.MaxDistance : double.PositiveInfinity);
        foreach (int leg in _legs)
        {
            double distance = ((stride.FootAt(leg) - place) with { Z = 0 }).Length();
            if (distance <= nearest.Distance && (stride.Stands(leg) || stride.Swings(leg)))
            {
                nearest = (leg, distance);
            }
        }

        return nearest.Leg >= 0 && stride.StompAt(nearest.Leg, place) is { } ground ? (nearest.Leg, ground) : null;
    }

    // Its target may have gone under a roof while it wound up; then nothing happens, and it waits as after a stomp.
    private void Raise(double now, ArcSituation situation)
    {
        (_raisedAt, _downAt) = (now, null);
        if (Aim(situation) is not { } aim)
        {
            return;
        }

        // Not always the target it wound up for.
        (_leg, _target, _run.Works) = (aim.Leg, situation.Target, true);
        stride.Stomp(aim.Leg, aim.Ground, blow.TimerSeconds);
    }

    private void Land(double now, WorldArc arc, int leg, IArcSurroundings world)
    {
        Vector3D origin = (stride.FootAt(leg) + (ArcHoverMath.Up * stomp.OriginHeight)).ToVector3D();
        ArcBlastHits? hits = world.Reach(arc, blow, origin);
        world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"stomped, reaching {hits?.Players.Count ?? 0} players"), now);
        world.Hurt(arc, blow, origin, hits, now, blow.Damage[0].Type);
    }

    private void LetGo()
    {
        if (_leg is not { } leg)
        {
            return;
        }

        stride.EndStomp(leg);
        _leg = null;
    }
}
