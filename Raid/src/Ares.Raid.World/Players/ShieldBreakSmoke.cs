using Ares.Common.Game.Players;

namespace Ares.Raid.World.Players;

/// <summary>
/// When a character with an augment for it lets a Li'l Smoke Grenade fall: each time its shield breaks (the skill Emergency Smoke),
/// also by a hit that downs or kills it, but not again before a while is over (<see cref="AugmentSkillRules.EmergencySmokeCooldownSeconds"/>).
/// <para>Not thread-safe: the raid's game loop owns it.</para>
/// </summary>
public sealed class ShieldBreakSmoke
{
    private double _readyAt = double.NegativeInfinity;
    private bool _due;

    /// <summary>Starts with a grenade ready.</summary>
    /// <param name="vitals">The character's vitals.</param>
    /// <param name="rules">How often a break gives one.</param>
    public ShieldBreakSmoke(PlayerVitals vitals, AugmentSkillRules rules)
    {
        ArgumentNullException.ThrowIfNull(vitals);
        ArgumentNullException.ThrowIfNull(rules);
        vitals.Damaged += outcome =>
        {
            if (!outcome.ShieldBroke || vitals.Time < _readyAt)
            {
                return;
            }

            _due = true;
            _readyAt = vitals.Time + rules.EmergencySmokeCooldownSeconds;
        };
    }

    /// <summary>Takes the grenade that a break since the last call lets fall.</summary>
    /// <returns>Whether there is one.</returns>
    public bool Take()
    {
        bool due = _due;
        _due = false;
        return due;
    }
}
