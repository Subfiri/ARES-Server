using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>
/// The pods an ARC throws up at a target it sensed a moment ago, whatever else it does. It winds up, which is the warning,
/// and throws one from one of its muzzles, leaning toward the target; the pod bursts into seekers later
/// (<see cref="ArcPodItem"/>).
/// </summary>
/// <param name="strike">The pods (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="profile">When it throws them.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
/// <param name="seed">Seed of which muzzle it throws from.</param>
internal sealed class ArcTrailStriking(ArcTrailStrike strike, ArcAbility ability, ArcStrikeProfile profile, ArcCapabilitySequence sequence, ArcFireLog log, int seed) : IArcAbility
{
    // Name of the log line of each pod.
    private const string EventName = "raid_arc_strike";

    private readonly ArcAbilityRun _run = new(ability, strike.Capability.WindUpSeconds, strike.Capability.WindDownSeconds, sequence, log, strike.Capability.ReadySeconds);
    private readonly Random _random = new(seed);

    // Whom it throws at and where they were last known to be.
    private ulong _target;
    private Vector3D _at;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Hazard;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <inheritdoc/>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || situation.Stunned || situation.Lifted || !strike.Capability.Works(situation.Health))
        {
            _run.Halt(now);
            return;
        }

        if (situation.TargetLocation is { } known && situation.Target != 0)
        {
            (_target, _at) = _run.Idle || situation.Target == _target ? (situation.Target, known) : (_target, _at);
        }

        if (_run.Idle)
        {
            if (situation is { TargetLocation: { } place, Target: not 0 } && situation.Distance >= strike.MinDistance && situation.Distance <= strike.MaxDistance
                && now - situation.SensedAt <= profile.SensedSeconds)
            {
                _run.Start(now, situation.Target, place);
            }

            return;
        }

        if (!_run.Update(now, over: true))
        {
            return;
        }

        _run.Works = true;
        ArcPose pose = world.Pose(arc);
        Transform muzzle = strike.Muzzles[_random.Next(strike.Muzzles.Count)].Transform;
        Double3 way = Double3.From(ArcGunnery.MuzzleDirection(pose, muzzle));
        Double3 from = Double3.From(ArcGunnery.Muzzle(pose, muzzle)) + (way * strike.OutOffset);
        way = ArcHoverMath.Toward(way, ArcHoverMath.SafeNormal(Double3.From(_at) - from), strike.TiltDegrees, ArcHoverMath.Up);
        world.ThrowPod(arc, strike, from.ToVector3D(), (way * strike.PodSpeed).ToVector3D(), _target, _at, now);
        world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"throws a pod at a target {situation.Distance / 100:0} m away"), now);
    }
}
