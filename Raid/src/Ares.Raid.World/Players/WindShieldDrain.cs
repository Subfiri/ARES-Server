using Ares.Structs.Game.Characters;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The strong wind of a storm draining the shield of a character outdoors (<see cref="WindExposure"/>): a little at a
/// time, without a hit. Called on the game loop only.
/// </summary>
/// <param name="exposure">How the round's wind blows.</param>
public sealed class WindShieldDrain(WindExposure exposure)
{
    private readonly WindExposure _exposure = exposure ?? throw new ArgumentNullException(nameof(exposure));
    private double _exposedSeconds;
    private double? _advancedAt;

    /// <summary>Goes on to a time, draining the shield for each period the character has spent in the wind.</summary>
    /// <param name="player">The character's player.</param>
    /// <param name="blows">Whether the strong wind blows on the character.</param>
    /// <param name="now">World time, in seconds.</param>
    public void Advance(RaidPlayer player, bool blows, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        double seconds = Math.Max(0, now - (_advancedAt ?? now));
        _advancedAt = now;
        if (!blows || player.Sheltered || player.Invulnerable || player.Vitals is { Status: not PlayerStateStatus.Alive } or { HasShield: false })
        {
            return;
        }

        _exposedSeconds += seconds;
        double periods = Math.Floor(_exposedSeconds / _exposure.ShieldDrainSeconds);
        double shield = player.Vitals.Shield.Health;
        _exposedSeconds -= periods * _exposure.ShieldDrainSeconds;
        if (periods > 0 && shield > 0)
        {
            _ = player.Vitals.SetShieldHealth(shield - (periods * _exposure.ShieldDrain));
        }
    }
}
