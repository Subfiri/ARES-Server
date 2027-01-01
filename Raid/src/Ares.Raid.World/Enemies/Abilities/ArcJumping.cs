using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What came of an ARC's jumps at an update.</summary>
/// <param name="Landed">The jump it landed from just now, or null.</param>
/// <param name="GivesUp">Whether it is stuck and its jumps did not get it free.</param>
internal readonly record struct ArcJumpOutcome(ArcJump? Landed, bool GivesUp);

/// <summary>
/// The jumps of one ARC that walks. In combat it jumps onto a target it senses, or to one it has only a long way to. When it
/// is stuck it jumps to some place around it. Either way it stops, winds up, is thrown and lands, which hurts whoever is
/// near, and then has to wait for its next jump.
/// </summary>
internal sealed class ArcJumping
{
    // When nothing lets it jump at its target it looks again after this many seconds.
    private const double RetrySeconds = 0.5;

    // How far from it the place it jumps to when it is stuck is, in centimetres, how far that may be from straight above it,
    // in degrees, and how many places it tries.
    private const double FreeDistance = 2000;
    private const double FreeAngle = 45;
    private const int FreeTries = 8;

    private readonly ArcJumpProfile _profile;
    private readonly ArcWalking _walking;
    private readonly IArcJumper _stride;
    private readonly CollisionWorld? _collision;
    private readonly ArcStuck _stuck;
    private readonly Random _random;
    private readonly ArcFireLog _log;
    private readonly (ArcJump Jump, ArcAbilityRun Run)? _attack;
    private readonly (ArcJump Jump, ArcAbilityRun Run)? _free;
    private (ArcJump Jump, ArcAbilityRun Run)? _current;
    private double? _combatAt;
    private double _retryAt = double.NegativeInfinity;
    private double _freedAt = double.NegativeInfinity;
    private int _freed;

    /// <summary>The jumps of an ARC.</summary>
    /// <param name="jumps">Its jumps (game data).</param>
    /// <param name="abilities">Their capabilities.</param>
    /// <param name="profile">When it jumps.</param>
    /// <param name="walking">What moves it.</param>
    /// <param name="stride">Its body, which jumps.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="sequence">The ARC's sequence.</param>
    /// <param name="log">The ARC's log.</param>
    /// <param name="seed">Seed of where it jumps when it is stuck.</param>
    public ArcJumping(IReadOnlyList<ArcJump> jumps, IReadOnlyList<ArcAbility> abilities, ArcJumpProfile profile, ArcWalking walking, IArcJumper stride, CollisionWorld? collision,
        ArcCapabilitySequence sequence, ArcFireLog log, int seed)
    {
        (_profile, _walking, _stride, _collision, _stuck, _random) = (profile, walking, stride, collision, new ArcStuck(profile.Stuck.Distance, profile.Stuck.Seconds), new Random(seed));
        _log = log;
        (_attack, _free) = (Of(frees: false), Of(frees: true));
        return;

        (ArcJump, ArcAbilityRun)? Of(bool frees) =>
            jumps.FirstOrDefault(one => one.Frees == frees) is { } jump && abilities.FirstOrDefault(one => one.CapabilityId == jump.CapabilityId) is { } ability
                ? (jump, new ArcAbilityRun(ability, jump.WindUpSeconds + profile.WindUpExtraSeconds, jump.WindDownSeconds + profile.WindDownExtraSeconds, sequence, log, jump.ReadySeconds))
                : null;
    }

    /// <summary>Whether it jumps or is about to: the ARC keeps its place for it.</summary>
    public bool Busy => _current is { Run.Busy: true };

    /// <summary>Whether it neither jumps nor waits for its next jump.</summary>
    public bool Idle => _current is null or { Run.Idle: true };

    /// <summary>Whether it took off and has not landed.</summary>
    public bool Flies { get; private set; }

    /// <summary>Moves it on to a time.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="situation">The ARC and its target now.</param>
    /// <param name="shockwaveAt">Raid clock at which its last shockwave went off, in seconds.</param>
    /// <returns>What came of it.</returns>
    public ArcJumpOutcome Update(double now, ArcSituation situation, double shockwaveAt)
    {
        _combatAt = situation.InCombat ? _combatAt ?? now : null;
        if (situation.Dead)
        {
            Flies = false;
            _attack?.Run.Halt(now);
            _free?.Run.Halt(now);
            return default;
        }

        ArcJump? landed = null;
        if (Flies && !_stride.Airborne)
        {
            (Flies, landed) = (false, _current?.Jump);
        }

        GoOn(now, situation);
        if (landed is not null)
        {
            _log.Add(new ArcJumpEffectMessage(now, Lands: true, landed.Area.Radius, _walking.Pose.Location));
        }

        return new ArcJumpOutcome(landed, Idle && !situation.Held && Decide(now, situation, shockwaveAt));
    }

    // Moves on the jump that runs. One that wound up goes off, even when what it belongs to broke meanwhile in the air.
    private void GoOn(double now, ArcSituation situation)
    {
        if (_current is not { } current || current.Run.Idle)
        {
            return;
        }

        if (current.Run.Prepares && !Works(current.Jump, situation.Health))
        {
            current.Run.Halt(now);
        }
        else if (current.Run.Update(now, over: !Flies) && Plan(current.Jump, situation) is { } plan)
        {
            current.Run.Works = Flies = true;
            _stride.Jump(plan);
            _log.Add(new ArcJumpEffectMessage(now, Lands: false, current.Jump.Area.Radius, _walking.Pose.Location));
        }
    }

    // Starts a jump when it is time for one; true when it is stuck and has tried often enough.
    private bool Decide(double now, ArcSituation situation, double shockwaveAt)
    {
        double legs = _stride.LegsLeft;
        if (_stuck.Update(now, _stride.Location, _walking.Wants, legs))
        {
            _freed = now - _freedAt > _profile.Stuck.FreeSeconds ? 0 : _freed;
            if (_freed >= _profile.Stuck.Jumps)
            {
                return true;
            }

            if (_free is { } free && Works(free.Jump, situation.Health))
            {
                (_freed, _freedAt, _current) = (_freed + 1, now, free);
                free.Run.Start(now, 0, _walking.Pose.Location);
            }
            else
            {
                return true;
            }
        }
        else if (_attack is { } attack && now >= _retryAt && legs > 0 && situation.TargetLocation is { } target && Attacks(now, attack.Jump, situation, target, shockwaveAt))
        {
            if (Plan(attack.Jump, situation) is null)
            {
                _retryAt = now + RetrySeconds;
                return false;
            }

            _current = attack;
            attack.Run.Start(now, situation.Target, target);
        }

        return false;
    }

    private bool Attacks(double now, ArcJump jump, ArcSituation situation, Vector3D target, double shockwaveAt)
    {
        if (_combatAt is not { } since || now - since < _profile.CombatSeconds || _stride.Tilt > _profile.MaxTilt || !Works(jump, situation.Health))
        {
            return false;
        }

        Double3 way = Double3.From(target) - _stride.Location;
        double far = Math.Sqrt((way.X * way.X) + (way.Y * way.Y));
        double age = now - situation.SensedAt;
        return (Within(_profile.Attack, far, age) && now - shockwaveAt >= _profile.AfterShockwaveSeconds)
            || (Within(_profile.Gap, far, age) && _walking.Detour >= _profile.GapDetour);
    }

    // Whether enough of the parts of a jump are unbroken for it to work.
    private static bool Works(ArcJump jump, IReadOnlyList<double> health) =>
        ArcCapabilityRules.Works(jump.PartIds, jump.RequiredIntactness, health);

    private static bool Within(ArcJumpRange range, double distance, double age) => distance >= range.MinDistance && distance <= range.MaxDistance && age <= range.SensedSeconds;

    // The jump it takes now: onto its target, unless it lost that or something is in the way, or to get free.
    private ArcJumpPlan? Plan(ArcJump jump, ArcSituation situation)
    {
        Double3 from = _stride.Location;
        if (!jump.Frees)
        {
            return situation.TargetLocation is { } target && Onto(jump, from, Double3.From(target), Double3.From(situation.TargetVelocity)) is { } onto
                && onto.Fits(_collision, from, _walking.Height)
                ? onto
                : null;
        }

        // To get free it takes the first way that brings it to ground it can walk on, or else the first it can take at all.
        ArcJumpPlan? any = null;
        for (int tries = 0; tries < FreeTries; tries++)
        {
            double off = FreeAngle * Math.Sqrt(_random.NextDouble()) * Math.PI / 180;
            double turn = 2 * Math.PI * _random.NextDouble();
            Double3 way = new(Math.Sin(off) * Math.Cos(turn), Math.Sin(off) * Math.Sin(turn), Math.Cos(off));
            ArcJumpPlan? plan = ArcJumpPlan.Over(jump, from, from + (way * FreeDistance));
            if (plan is { } found && _stride.Frees(found))
            {
                return plan;
            }

            any ??= plan;
        }

        return any;
    }

    // The jump onto its target. Where that stands on no ground the ARC could walk on from, it lands as near as there is some,
    // when what the landing does still reaches that far.
    private ArcJumpPlan? Onto(ArcJump jump, Double3 from, Double3 target, Double3 velocity)
    {
        if (ArcJumpPlan.Onto(jump, from, target, velocity) is not { } plan || _stride.Standable(plan.Landing, jump.Area.Radius) is not { } landing)
        {
            return null;
        }

        return landing == plan.Landing ? plan : ArcJumpPlan.Onto(jump, from, target + (landing - plan.Landing), velocity);
    }
}
