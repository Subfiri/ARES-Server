namespace Ares.Raid.World.Players;

/// <summary>
/// Deploys a small smoke cloud when a character with Emergency Smoke has its shield broken while alive.
/// The fixed cooldown is native-only (not serialized in the extracted game data); pass a positive value once verified.
/// <para>Not thread-safe: the raid's game loop owns it.</para>
/// </summary>
public sealed class ShieldBreakSmoke
{
    private readonly double _cooldownSeconds;
    private double _readyAt = double.NegativeInfinity;
    private bool _pending;

    /// <summary>Starts with Emergency Smoke ready.</summary>
    /// <param name="vitals">The character's vitals.</param>
    /// <param name="cooldownSeconds">Cooldown between triggers in seconds (0 when the native default is unknown).</param>
    public ShieldBreakSmoke(PlayerVitals vitals, double cooldownSeconds = 0)
    {
        ArgumentNullException.ThrowIfNull(vitals);
        _cooldownSeconds = cooldownSeconds;
        vitals.Damaged += outcome =>
        {
            if (!outcome.ShieldBroke || vitals.IsDead || vitals.IsDbno || vitals.Time < _readyAt)
            {
                return;
            }

            _pending = true;
            _readyAt = vitals.Time + _cooldownSeconds;
        };
    }

    /// <summary>Takes a pending smoke trigger if one fired since the last call.</summary>
    /// <returns>True if the raid should spread an Emergency Smoke cloud at the player's position.</returns>
    public bool TakeTrigger()
    {
        if (!_pending)
        {
            return false;
        }

        _pending = false;
        return true;
    }
}
