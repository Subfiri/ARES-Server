using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>An ARC that tells the ARCs around it whom it knows of, whenever it sensed someone anew and not too often.</summary>
/// <param name="call">The call (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="profile">When it calls.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
/// <param name="blind">
/// Whether it sees nobody. Its call is then as old as what it felt: two that feel the same player would otherwise take each other's calls
/// for news, and tell each other for ever.
/// </param>
internal sealed class ArcAlertCalling(ArcAlertCall call, ArcAbility ability, ArcHazardAlertProfile profile, ArcCapabilitySequence sequence, ArcFireLog log, bool blind = false) : IArcAbility
{
    // Name of the log line of each call.
    private const string EventName = "raid_arc_network_alert";

    private readonly ArcAbilityRun _run = new(ability, call.Capability.WindUpSeconds, call.Capability.WindDownSeconds, sequence, log, call.Capability.ReadySeconds);
    private double _againAt = double.NegativeInfinity;

    // When it sensed what it told of last, whom that was and where they were.
    private double _toldOf = double.NegativeInfinity;
    private ulong _target;
    private Vector3D _place;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Call;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <inheritdoc/>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || situation.Stunned || situation.Lifted || !call.Capability.Works(situation.Health))
        {
            _run.Halt(now);
            return;
        }

        if (_run.Idle)
        {
            Start(now, situation);
            return;
        }

        if (!_run.Update(now, over: true))
        {
            return;
        }

        _run.Works = true;
        int told = world.Tell(arc, _target, _place, call.Range, profile.Awareness, blind ? _toldOf : now);
        if (told > 0)
        {
            world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"tells {told} ARCs whom it knows of"), now);
        }
    }

    private void Start(double now, ArcSituation situation)
    {
        if (now < _againAt || situation is not { TargetLocation: { } place, Target: not 0 } || situation.SensedAt <= _toldOf)
        {
            return;
        }

        (_againAt, _toldOf, _target, _place) = (now + profile.AgainSeconds, situation.SensedAt, situation.Target, place);
        _run.Start(now, situation.Target, place);
    }
}
