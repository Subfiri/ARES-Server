using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Characters;

/// <summary>
/// The effects of an electric shock that stuns a raider, as their classes define them. The stun applies the slow with
/// itself and, once it has run its time, the immunity. Each is held once per target: another stun while one runs is
/// refused and leaves the running one as it is. The immunity's tag removes the slow and the stun and refuses new ones, so
/// after an uninterrupted stun the slow ends with it, before its own duration.
/// </summary>
public static class ElectrifiedEffects
{
    /// <summary>The value the slow gives the <c>MaxSpeedModifier</c> attribute.</summary>
    public const float SlowMaxSpeedModifier = 0.2f;

    /// <summary>The stun of a Hornet's stun bolt. Its period executes nothing.</summary>
    public static GameplayEffectDefinition Stun { get; } = Timed(GameNames.ElectrifiedEffects.HornetStun, 1, 0.1, [], [],
        GameNames.ElectrifiedTags.StunGrantedTags);

    /// <summary>The stun of a Jolt Mine. It lasts longer than its slow and grants the same tags.</summary>
    public static GameplayEffectDefinition JoltMineStun { get; } = Timed(GameNames.ElectrifiedEffects.JoltMineStun, 4, 0.1, [], [],
        GameNames.ElectrifiedTags.StunGrantedTags);

    /// <summary>The stun of a Showstopper. It ends before its slow would and grants the same tags.</summary>
    public static GameplayEffectDefinition ShowstopperStun { get; } = Timed(GameNames.ElectrifiedEffects.ShowstopperStun, 2, 0.1, [], [],
        GameNames.ElectrifiedTags.StunGrantedTags);

    /// <summary>The stuns that the bursts of raiders' own items apply.</summary>
    public static IReadOnlyList<GameplayEffectDefinition> BlastStuns { get; } = [JoltMineStun, ShowstopperStun];

    /// <summary>The stun of a giant's shockwave, which lasts as long as its slow and grants the same tags.</summary>
    public static GameplayEffectDefinition GiantStun { get; } = Timed(GameNames.ElectrifiedEffects.GiantStun, 3, 0.1, [], [],
        GameNames.ElectrifiedTags.StunGrantedTags);

    /// <summary>The slow the stun applies with itself.</summary>
    public static GameplayEffectDefinition Slow { get; } = Timed(GameNames.ElectrifiedEffects.Slow, 3, 0,
        [
            new GameplayEffectModifier(PropertyNames.MaxSpeedModifier, GameplayModifierOperation.Override, GameplayMagnitudeKind.ScalableFloat,
                SlowMaxSpeedModifier, 0, 0, null, GameplayAttributeSource.Source, false),
        ],
        [], []);

    /// <summary>The immunity to electric shocks after the stun.</summary>
    public static GameplayEffectDefinition Immunity { get; } = Timed(GameNames.ElectrifiedEffects.Immunity, 3, 0, [],
        [GameNames.ElectrifiedTags.Immunity], [GameNames.ElectrifiedTags.Immunity]);

    private static GameplayEffectDefinition Timed(string effectClass, double seconds, double period, IReadOnlyList<GameplayEffectModifier> modifiers,
        IReadOnlyList<string> assetTags, IReadOnlyList<string> grantedTags) =>
        new(effectClass, GameplayEffectDurationPolicy.HasDuration, seconds, period, true, GameplayPeriodInhibitionPolicy.NeverReset, modifiers, assetTags,
            grantedTags, [], [], []);
}
