namespace Ares.Structs.Game.Characters;

/// <summary>
/// The effect of a raider who was just revived, as its class defines it: while they get up they neither move, jump, fire nor
/// aim. It is the same after a revive and after a defibrillator.
/// </summary>
public static class GettingUpEffect
{
    /// <summary>The effect.</summary>
    public static GameplayEffectDefinition Definition { get; } = new(GameNames.DownedEffects.Revived, GameplayEffectDurationPolicy.HasDuration,
        PlayerDownedDefaults.GettingUpSeconds, 0, false, GameplayPeriodInhibitionPolicy.NeverReset, [], [], GameNames.DownedTags.RevivedEffectGrantedTags, [], [], []);
}
