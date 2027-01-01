using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The dome an ARC puts up around itself while it fights (<see cref="ArcDome"/>). It goes on fighting meanwhile. The dome goes
/// down when its time is over, and at once when the ARC is stunned, staggers or dies.
/// </summary>
/// <param name="ability">The capability.</param>
/// <param name="profile">When it puts it up.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcShield(ArcAbility ability, ArcShieldProfile profile, ArcCapabilitySequence sequence, ArcFireLog log) : IArcAbility
{
    // Name of the log line of each time a dome goes up or down.
    private const string EventName = "raid_arc_shield";

    private readonly ArcAbilityRun _run = new(ability, profile.WindUpSeconds, profile.WindDownSeconds, sequence, log);
    private double? _fightsSince;
    private double _upSince;

    /// <summary>How large its dome is and when it is up.</summary>
    public ArcShieldProfile Profile => profile;

    /// <summary>The dome as clients see it.</summary>
    public ArcShieldView View { get; private set; } = new(false, ArcDome.MostHits);

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Shield;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <summary>Never: the ARC walks on.</summary>
    public bool HoldsStill => false;

    /// <summary>Never: the ARC goes on attacking.</summary>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        _fightsSince = situation is { InCombat: true, Target: not 0 } ? _fightsSince ?? now : null;
        if (situation.Dead)
        {
            Lower(now, arc, world);
            _run.Halt(now);
            return;
        }

        if (_run.Idle)
        {
            if (situation.Choice is not { KeepsShieldDown: true } && now - _fightsSince >= profile.CombatSeconds && now - situation.SensedAt <= profile.SensedSeconds)
            {
                _run.Start(now, situation.Target, situation.TargetLocation ?? situation.Location);
            }

            return;
        }

        if (situation.Stunned)
        {
            Lower(now, arc, world);
            if (_run.Prepares)
            {
                _run.Halt(now);
                return;
            }
        }

        if (View.Up && now - _upSince >= profile.Seconds)
        {
            // Its time is over: that also takes the hits it had left.
            Lower(now, arc, world);
            View = View with { Hits = 0 };
        }

        if (!_run.Update(now, over: !View.Up))
        {
            return;
        }

        (_run.Works, _upSince, View) = (true, now, new ArcShieldView(true, ArcDome.MostHits));
        world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"put up its shield for {profile.Seconds:0.#} s"), now);
    }

    /// <inheritdoc/>
    public void Abandon(double now, WorldArc arc, IArcSurroundings world) => View = View with { Up = false };

    private void Lower(double now, WorldArc arc, IArcSurroundings world)
    {
        if (!View.Up)
        {
            return;
        }

        View = View with { Up = false };
        world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"lost its shield after {now - _upSince:0.0} s"), now);
    }
}

/// <summary>The dome of an ARC as its clients see it.</summary>
/// <param name="Up">Whether it is up.</param>
/// <param name="Hits">How many hits it has left, which is only shown.</param>
public readonly record struct ArcShieldView(bool Up, double Hits);
