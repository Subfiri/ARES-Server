using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>
/// The character's mood after a tick (<c>FPendulumMoodState</c>): how long it stays in combat alertness, and what the item
/// in hand did on the tick before. The client simulates it from its own state each tick; frames carry the same values.
/// </summary>
/// <param name="CooldownSeconds">Seconds left in combat (<c>InCombatCooldown</c>, a single-precision value).</param>
/// <param name="Combat">Whether the character is in combat alertness (<c>Alertness</c> combat, else exploration).</param>
/// <param name="LastFired">Whether the item in hand was firing (<c>bLastFired</c>).</param>
/// <param name="LastReloaded">Whether the weapon in hand was reloading (<c>bLastReloaded</c>).</param>
/// <param name="LastEquipped">Whether the inventory had an equip target (<c>bLastEquipped</c>).</param>
public readonly record struct PawnMood(float CooldownSeconds, bool Combat, bool LastFired, bool LastReloaded, bool LastEquipped)
{
    /// <summary>A character's mood at the start: exploring, out of combat.</summary>
    public static PawnMood Initial => default;

    /// <summary>The cooldown on the action state's timer field of range <paramref name="maximum"/>.</summary>
    /// <param name="maximum">The field's range (its maximum value plus one).</param>
    /// <returns>The field value.</returns>
    public ulong CooldownValue(ulong maximum)
    {
        if (maximum <= 1 || !float.IsFinite(CooldownSeconds) || CooldownSeconds <= 0)
        {
            return 0;
        }

        double scaled = Math.Round(CooldownSeconds * (maximum - 1) / MoodStateParameters.CooldownRangeSeconds);
        return (ulong)Math.Clamp(scaled, 0, maximum - 1);
    }

    /// <summary>The alertness field value.</summary>
    public ulong AlertnessValue => (ulong)(Combat ? MoodStateParameters.CombatAlertness : MoodStateParameters.ExplorationAlertness);
}
