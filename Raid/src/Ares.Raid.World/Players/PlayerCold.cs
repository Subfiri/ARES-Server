using Ares.Structs.Game.Characters;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>How cold a character is, as its clients are shown it.</summary>
/// <param name="Temperature">From 1, warm, to 0.</param>
/// <param name="Wetness">From 0, dry, to 1.</param>
/// <param name="Snow">Snow on the character, from 0 to 1.</param>
/// <param name="Indoors">Whether the character is indoors.</param>
public readonly record struct ColdLevels(double Temperature, double Wetness, double Snow, bool Indoors)
{
    // A frame makes the client take over the server's whole character state, so small steps are not worth one.
    private const double Step = 0.02;

    /// <summary>A warm and dry character outdoors.</summary>
    public static ColdLevels Warm { get; } = new(1, 0, 0, false);

    /// <summary>Whether a client that was shown other levels has to be shown these at once: the character went in or out.</summary>
    /// <param name="shown">What the client was shown.</param>
    /// <returns>True when it does.</returns>
    public bool Crossed(ColdLevels shown) => Indoors != shown.Indoors;

    /// <summary>Whether one of these levels moved visibly from others, or reached an end it had not.</summary>
    /// <param name="shown">What the client was shown.</param>
    /// <returns>True when one did.</returns>
    public bool Moved(ColdLevels shown) => Moved(Temperature, shown.Temperature) || Moved(Wetness, shown.Wetness) || Moved(Snow, shown.Snow);

    private static bool Moved(double level, double shown) => Math.Abs(level - shown) >= Step || (level is <= 0 or >= 1 && !level.Equals(shown));
}

/// <summary>
/// The cold of a raid on a character (<see cref="ColdExposure"/>): outdoors it cools and gets covered in snow, indoors it
/// warms up and the snow melts. Outdoors below the freezing temperature it freezes: <see cref="FreezingEffect"/> hurts it
/// each second until it finds shelter. Where only a flash freeze is cold, everywhere outside it counts as indoors. Dying and
/// leaving the raid end it. Times are the raid's world time, in seconds.
/// </summary>
public sealed class PlayerCold
{
    private readonly Lock _lock = new();
    private readonly ColdExposure _exposure;
    private readonly PlayerVitals _vitals;
    private ColdLevels _levels;
    private double? _freezingSince;
    private double? _advancedAt;
    private int _executions;
    private bool _closed;

    /// <summary>Creates the state of a warm character.</summary>
    /// <param name="exposure">How the raid's cold works.</param>
    /// <param name="vitals">The character's vitals: a dead one does not freeze.</param>
    /// <param name="effect">What hurts one that freezes.</param>
    /// <param name="indoors">Whether it counts as indoors until the first <see cref="Advance"/>.</param>
    public PlayerCold(ColdExposure exposure, PlayerVitals vitals, FreezingEffect effect, bool indoors)
    {
        _exposure = exposure ?? throw new ArgumentNullException(nameof(exposure));
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        Effect = effect ?? throw new ArgumentNullException(nameof(effect));
        _levels = ColdLevels.Warm with { Indoors = indoors };
        _vitals.StatusChanged += _ =>
        {
            if (Dead)
            {
                Thaw();
            }
        };
    }

    /// <summary>What hurts the character while it freezes.</summary>
    public FreezingEffect Effect { get; }

    /// <summary>How cold the character is.</summary>
    public ColdLevels Levels
    {
        get
        {
            lock (_lock)
            {
                return _levels;
            }
        }
    }

    /// <summary>World time the cold started to hurt the character; null while it does not.</summary>
    public double? FreezingSince
    {
        get
        {
            lock (_lock)
            {
                return _freezingSince;
            }
        }
    }

    private bool Dead => _vitals.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno);

    /// <summary>Cools or warms the character up to a time.</summary>
    /// <param name="indoors">Whether it is indoors.</param>
    /// <param name="spawnedAt">World time it spawned, from which the grace period runs.</param>
    /// <param name="now">World time.</param>
    /// <returns>How many times the freezing effect hurts it.</returns>
    public int Advance(bool indoors, double spawnedAt, double now)
    {
        lock (_lock)
        {
            if (_closed || Dead || !double.IsFinite(now))
            {
                return 0;
            }

            // Outdoors the cold counts from the end of the grace period.
            double from = _advancedAt ?? now;
            _advancedAt = Math.Max(now, from);
            double effectiveSpawn = double.IsFinite(spawnedAt) ? spawnedAt : from;
            double seconds = Math.Max(0, now - (indoors ? from : Math.Max(from, effectiveSpawn + _exposure.GraceSeconds)));
            _levels = indoors ? Sheltered(seconds) : Exposed(seconds);
            if (indoors || _levels.Temperature >= _exposure.FreezingTemperature || Effect.Definition.Period <= 0)
            {
                if (indoors || _levels.Temperature >= _exposure.FreezingTemperature)
                {
                    (_freezingSince, _executions) = (null, 0);
                }

                return 0;
            }

            double since = _freezingSince ??= now;
            int due = (int)Math.Floor((now - since) / Effect.Definition.Period);
            int executions = Math.Max(0, due - _executions);
            _executions = Math.Max(_executions, due);
            return executions;
        }
    }

    /// <summary>The character left the raid: it does not freeze any more.</summary>
    internal void Close()
    {
        lock (_lock)
        {
            _closed = true;
            _freezingSince = null;
        }
    }

    private void Thaw()
    {
        lock (_lock)
        {
            _freezingSince = null;
        }
    }

    private ColdLevels Exposed(double seconds) => new(
        Math.Max(0, _levels.Temperature - (seconds / _exposure.CoolSeconds)),
        Math.Max(0, _levels.Wetness - (seconds / _exposure.SnowMeltSeconds)),
        Math.Min(1, _levels.Snow + (seconds / _exposure.SnowSeconds)),
        false);

    // Melting snow wets the character until little of it is left; then the character dries.
    private ColdLevels Sheltered(double seconds)
    {
        double melted = seconds / _exposure.SnowMeltSeconds;
        double wetness = _levels.Snow > _exposure.SnowWetnessPoint ? _levels.Wetness + melted : _levels.Wetness - melted;
        return new ColdLevels(Math.Min(1, _levels.Temperature + (seconds / _exposure.WarmSeconds)), Math.Clamp(wetness, 0, 1), Math.Max(0, _levels.Snow - melted), true);
    }
}
