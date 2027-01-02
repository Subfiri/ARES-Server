using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>The landing or the docking of an ARC that carries raiders to a ship: it winds up and goes, and it is over once the ARC is there or has given up.</summary>
/// <param name="capability">The capability (game data).</param>
/// <param name="ability">What clients are told of it.</param>
/// <param name="ground">How the ARC is moved.</param>
/// <param name="wish">What the ARC asks for when it wants it: <see cref="ArcFloatWish.Land"/> or <see cref="ArcFloatWish.Dock"/>.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcFerryRun(ArcTimedCapability capability, ArcAbility ability, ArcFerrying ground, ArcFloatWish wish, ArcCapabilitySequence sequence, ArcFireLog log) : IArcAbility
{
    // Name of the log line of each landing and docking.
    private const string EventName = "raid_arc_ferry";

    private readonly ArcAbilityRun _run = new(ability, capability.WindUpSeconds, capability.WindDownSeconds, sequence, log, capability.ReadySeconds);

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Hazard;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <inheritdoc/>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    private bool Goes => wish == ArcFloatWish.Land ? ground.Floater.Landing is ArcLandingState.Descending or ArcLandingState.NearlyLanded : ground.Status == ArcDockingState.Docking;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        bool gaveUp = _run is { Idle: false, Prepares: true } && ground.Wish != wish;
        if (situation.Dead || situation.Stunned || situation.Lifted || !capability.Works(situation.Health) || gaveUp)
        {
            _run.Halt(now);
            return;
        }

        if (_run.Idle)
        {
            if (ground.Wish == wish)
            {
                _run.Start(now, 0, situation.Location);
            }

            return;
        }

        if (!_run.Update(now, over: !Goes))
        {
            return;
        }

        _run.Works = true;
        if (wish == ArcFloatWish.Land)
        {
            ground.Land();
        }
        else
        {
            ground.Dock();
        }

        world.Log(EventName, arc, wish == ArcFloatWish.Land ? "lands" : "docks at the ship", now);
    }
}
