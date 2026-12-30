namespace Ares.Raid.World.Players;

/// <summary>
/// A wait that every hit with damage starts again, also one the shield takes. A hit that changes neither the character nor
/// its shield (<see cref="PlayerVitals.Damaged"/>) does not count. What a character does once it was left alone for a while
/// waits on one. Times are the raid's world time, in seconds.
/// <para>Not thread-safe: the raid's game loop owns it, like the vitals it follows.</para>
/// </summary>
public sealed class DamageCooldown
{
    private readonly PlayerVitals _vitals;

    // World time the wait ends.
    private double _readyAt = double.NegativeInfinity;

    /// <summary>Starts ready: a character that took no damage yet waits for nothing.</summary>
    /// <param name="vitals">The vitals of the character whose damage starts the wait again.</param>
    /// <param name="seconds">How long the wait lasts after a hit.</param>
    /// <param name="hitWhileReady">
    /// What a hit does that lands while nothing is waited for; nothing by default. When it returns false, the hit starts no wait.
    /// </param>
    public DamageCooldown(PlayerVitals vitals, double seconds, Func<bool>? hitWhileReady = null)
    {
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        _vitals.Damaged += outcome =>
        {
            if (!(outcome.RawDamage > 0))
            {
                return;
            }

            if (!IsReady(_vitals.Time) || hitWhileReady?.Invoke() != false)
            {
                Restart(seconds);
            }
        };
    }

    /// <summary>Whether nothing is waited for.</summary>
    /// <param name="now">World time.</param>
    /// <returns>True once the wait is over.</returns>
    public bool IsReady(double now) => now >= _readyAt;

    /// <summary>Starts a wait now, in place of the one that runs.</summary>
    /// <param name="seconds">How long it lasts.</param>
    public void Restart(double seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        if (double.IsNaN(seconds))
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "The duration cannot be NaN.");
        }

        _readyAt = _vitals.Time + seconds;
    }
}
