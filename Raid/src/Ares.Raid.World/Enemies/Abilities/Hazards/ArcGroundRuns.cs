using System.Globalization;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>
/// The shock an ARC that stands on its legs lets out again and again: it winds up, which is the warning, and then pushes
/// everybody near it away. It hurts nobody. It stops at once when the ARC has to take off in a hurry.
/// </summary>
/// <param name="thump">The shock (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="ground">How the ARC is moved.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcThumping(ArcThump thump, ArcAbility ability, ArcFloating ground, ArcCapabilitySequence sequence, ArcFireLog log) : IArcAbility
{
    // Name of the log line of each shock.
    private const string EventName = "raid_arc_thump";

    private readonly ArcAbilityRun _run = new(ability, thump.Capability.WindUpSeconds, thump.Capability.WindDownSeconds, sequence, log, thump.Capability.ReadySeconds);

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
        if (situation.Dead || situation.Stunned || situation.Lifted || !thump.Capability.Works(situation.Health) || ground.Wish == ArcFloatWish.EmergencyTakeoff)
        {
            _run.Halt(now);
            return;
        }

        if (_run.Idle)
        {
            if (ground.Wish == ArcFloatWish.Shock)
            {
                _run.Start(now, 0, situation.Location);
            }

            return;
        }

        if (!_run.Update(now, over: true))
        {
            return;
        }

        _run.Works = true;
        int pushed = 0;
        foreach (ReachedPlayer reached in world.Near(situation.Location, thump.Push.Radius))
        {
            world.Land(new ArcThrowLanding(arc, reached.Target, new Push(thump.Push.At(Double3.From(reached.Way).Length()), reached.Way)));
            pushed++;
        }

        world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"lets out its shock and pushes {pushed} players"), now);
    }
}

/// <summary>
/// A take-off of an ARC that stands on the ground: it winds up and leaves, and the mines around it go off some time later. The
/// usual one waits for the shock that runs; the quick one does not.
/// </summary>
/// <param name="takeoff">The take-off (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="ground">How the ARC is moved.</param>
/// <param name="thumping">The ARC's shock, or null for one without.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcTakingOff(ArcTakeoff takeoff, ArcAbility ability, ArcDrifting ground, ArcThumping? thumping, ArcCapabilitySequence sequence, ArcFireLog log) : IArcAbility
{
    // Name of the log line of each take-off.
    private const string EventName = "raid_arc_takeoff";

    private readonly ArcAbilityRun _run = new(ability, takeoff.Capability.WindUpSeconds, takeoff.Capability.WindDownSeconds, sequence, log, takeoff.Capability.ReadySeconds);

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Hazard;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <inheritdoc/>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    private ArcFloatWish Wish => takeoff.Emergency ? ArcFloatWish.EmergencyTakeoff : ArcFloatWish.Takeoff;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || situation.Stunned || situation.Lifted || !takeoff.Capability.Works(situation.Health) || (_run is { Idle: false, Prepares: true } && ground.Wish != Wish))
        {
            _run.Halt(now);
            return;
        }

        if (_run.Idle)
        {
            if (ground.Wish == Wish && thumping is not { Idle: false })
            {
                _run.Start(now, 0, situation.Location);
            }

            return;
        }

        if (!_run.Update(now, over: true))
        {
            return;
        }

        _run.Works = true;
        ground.TakeOff();
        world.TimeOutMines(arc, now);
        world.Log(EventName, arc, takeoff.Emergency ? "takes off in a hurry" : "takes off", now);
    }
}
