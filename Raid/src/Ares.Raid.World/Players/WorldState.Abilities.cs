using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The character's ability system component: its attribute sets, the granted abilities and the effect it spawns in with.</summary>
public sealed partial class WorldState
{
    // Replication id of the spawn-in effect in a character's active effects.
    private const int SpawnInEffectId = 1;

    /// <summary>Exports naming the character's ability system component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports and the component id.</returns>
    public static (ObjectExports Exports, ulong Root) AbilityExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        AbilitySystemComponentInfo component = CharacterDefaults.AbilitySystem;
        return (new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(player.AbilitySystem, player.Pawn, component.ComponentName, component.ExportChecksum),
        ]), player.AbilitySystem);
    }

    /// <summary>The ability system's actor info, before its attribute sets exist.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AbilityComponentContent(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.AbilitySystem, Replication.Encode(CharacterDefaults.AbilitySystem.Class, AbilityValues(player), Objects([player.Pawn])));
    }

    /// <summary>Registers the attribute sets on the ability system.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AttributeSetRegistration(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<ulong, string> objects = Objects([player.Controller, player.PlayerState, player.Pawn]);
        objects[player.AbilitySystem] = CharacterDefaults.AbilitySystem.Class;
        for (int index = 0; index < player.AttributeSets.Count; index++)
        {
            objects[player.AttributeSets[index]] = CharacterDefaults.AttributeSets[index].Class;
        }

        Dictionary<string, object?> values = AbilityValues(player);
        values[PropertyNames.SpawnedAttributes] = player.AttributeSets.Select(guid => (object?)guid).ToArray();
        return new StableSubobjectContent(player.AbilitySystem, Replication.Encode(CharacterDefaults.AbilitySystem.Class, values, objects));
    }

    /// <summary>The ability system's granted abilities.</summary>
    /// <param name="player">The player.</param>
    /// <param name="abilities">The abilities.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AbilityGrants(WorldPlayer player, IReadOnlyList<GrantedAbility> abilities)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActivatableAbilities, writer => ActivatableAbilities.WriteInitial(writer, abilities)));
    }

    /// <summary>Adds granted abilities to the ability system's fast array.</summary>
    /// <param name="player">The player.</param>
    /// <param name="arrayKey">The list's replication key after the change.</param>
    /// <param name="baseKey">The list's replication key the client last received (-1 before the first update).</param>
    /// <param name="abilities">The added abilities.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AbilityGrantsAdded(WorldPlayer player, int arrayKey, int baseKey, IReadOnlyList<GrantedAbility> abilities)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActivatableAbilities,
            writer => ActivatableAbilities.WriteAdded(writer, arrayKey, baseKey, abilities)));
    }

    /// <summary>Removes granted abilities from the ability system's fast array.</summary>
    /// <param name="player">The player.</param>
    /// <param name="arrayKey">The list's replication key after the change.</param>
    /// <param name="baseKey">The list's replication key the client last received.</param>
    /// <param name="replicationIds">Replication ids of the removed abilities.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AbilityGrantsRemoved(WorldPlayer player, int arrayKey, int baseKey, IReadOnlyList<int> replicationIds)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActivatableAbilities,
            writer => ActivatableAbilities.WriteRemoved(writer, arrayKey, baseKey, replicationIds)));
    }

    /// <summary>Adds the spawn-in effect to the character's active effects, which are empty before.</summary>
    /// <param name="player">The player.</param>
    /// <param name="effect">The effect's exported class default.</param>
    /// <param name="startedAt">World time the character spawned at, in seconds.</param>
    /// <param name="keys">The client's active effect keys before the change: no effect added yet.</param>
    /// <returns>The content and the keys after it.</returns>
    public (StableSubobjectContent Content, ActiveEffectKeys Keys) SpawnInEffectAdded(WorldPlayer player, ulong effect, double startedAt, ActiveEffectKeys keys)
    {
        ArgumentNullException.ThrowIfNull(player);
        ActiveEffectKeys after = keys.Next with { LastId = keys.LastId + 1 };
        if (after.LastId != SpawnInEffectId)
        {
            throw new InvalidOperationException("The spawn-in effect is the first effect a character gets");
        }

        ActiveEffect added = new(SpawnInEffectId, effect, SpawnInEffect.Seconds, (float)startedAt);
        return (new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActiveGameplayEffects,
            writer => ActiveGameplayEffects.WriteAdded(writer, after.Key, keys.BaseKey, [added]))), after);
    }

    /// <summary>Removes the spawn-in effect from the character's active effects.</summary>
    /// <param name="player">The player.</param>
    /// <param name="keys">The client's active effect keys before the change.</param>
    /// <returns>The content and the keys after it.</returns>
    public (StableSubobjectContent Content, ActiveEffectKeys Keys) SpawnInEffectRemoved(WorldPlayer player, ActiveEffectKeys keys) =>
        EffectsRemoved(player, [SpawnInEffectId], keys);

    private static Dictionary<string, object?> AbilityValues(WorldPlayer player) => new()
    {
        [PropertyNames.Replicates] = true,
        [PropertyNames.IsActive] = false,
        [PropertyNames.OwnerActor] = player.Pawn,
        [PropertyNames.AvatarActor] = player.Pawn,
    };
}
