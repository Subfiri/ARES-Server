using Ares.Structs.Game.Skills;

namespace Ares.Structs.Game.Characters;

/// <summary>
/// A class gameplay effect Blueprints derive from, with what its constructor sets: a Blueprint stores only what differs
/// from it.
/// </summary>
/// <param name="DurationPolicy">How long its effects last unless they say otherwise.</param>
/// <param name="AssetTags">The tags every effect of the class has.</param>
public sealed record GameplayEffectBaseClass(GameplayEffectDurationPolicy DurationPolicy, IReadOnlyList<string> AssetTags)
{
    /// <summary>The known base classes by script path.</summary>
    public static IReadOnlyDictionary<string, GameplayEffectBaseClass> ByPath { get; } = new Dictionary<string, GameplayEffectBaseClass>(StringComparer.Ordinal)
    {
        [GameplayEffectSchemas.GameplayEffectClass] = new(GameplayEffectDurationPolicy.Instant, []),
        [GameplayEffectSchemas.ConstructableGameplayEffectClass] = new(GameplayEffectDurationPolicy.Instant, []),
        [CharacterSkillAssets.EffectClass] = new(GameplayEffectDurationPolicy.Infinite, [CharacterSkillAssets.EffectTag]),
        [CharacterSkillAssets.LevelableEffectClass] = new(GameplayEffectDurationPolicy.Infinite, [CharacterSkillAssets.EffectTag]),
    };
}
