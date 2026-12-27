namespace Ares.Structs.Game.Characters;

/// <summary>
/// The effect that keeps a raider in place and does nothing else, as its class defines it: their own client ignores their
/// movement input while they have its tag.
/// </summary>
public static class ImmobilizedEffect
{
    /// <summary>The effect: it lasts until it is taken off.</summary>
    public static GameplayEffectDefinition Definition { get; } = new(GameNames.DownedEffects.Immobilized, GameplayEffectDurationPolicy.Infinite, null, 0, false,
        GameplayPeriodInhibitionPolicy.NeverReset, [], [], [GameNames.DownedTags.Immobilized], [], [], []);
}
