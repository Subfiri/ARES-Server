using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The replication keys of a character's active effects as one client has them. Every added or removed effect moves the
/// list's key on by one; element ids count up from 1 in the order effects are added.
/// </summary>
/// <param name="Key">The list's replication key after the latest change.</param>
/// <param name="Changed">Whether the client got a change of the list yet.</param>
/// <param name="LastId">Replication id of the latest added effect; 0 before the first.</param>
public readonly record struct ActiveEffectKeys(int Key, bool Changed, int LastId)
{
    /// <summary>The keys of a list the client has not had a change of.</summary>
    public static ActiveEffectKeys Initial { get; } = new(ActiveGameplayEffects.InitialKey, false, 0);

    /// <summary>The key the client last received, which the next change is based on (0 before the first change).</summary>
    public int BaseKey => Changed ? Key : 0;

    /// <summary>The keys after one more change.</summary>
    public ActiveEffectKeys Next => this with { Key = Key + 1, Changed = true };
}

/// <summary>The shield repair over time a character's health component shows (<c>RepairOverTimeState</c>) while it runs.</summary>
/// <param name="TargetValue">Shield charge the repair heads for (<c>ArmorHealTargetValue</c>).</param>
/// <param name="StartedAt">When the repair started (<c>StartDateTime</c>).</param>
/// <param name="UsedItemAssetId">Asset id of the item that started it (<c>UsedItemAssetId</c>).</param>
/// <param name="StartingArmorHealth">Shield charge when it started (<c>StartingArmorHealth</c>).</param>
/// <param name="MaxArmorHealth">The shield's maximum charge (<c>MaxArmorHealth</c>).</param>
public sealed record ShieldRepairShown(double TargetValue, DateTime StartedAt, long UsedItemAssetId, double StartingArmorHealth, double MaxArmorHealth);

/// <summary>Healing item use and healing as the client sees them: the item object's use state, the class of the item's effect and the health component's healing fields.</summary>
public sealed partial class WorldState
{
    /// <summary>
    /// The use state of a held item's object (<c>BeingUsedData</c>), which starts the client's use progress. Like every
    /// update of an item object it names the object's class and its owner, the character.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="itemObject">Network id of the item's object.</param>
    /// <param name="itemClass">Static id of the object's class.</param>
    /// <param name="state">
    /// The use state; only whether the use runs is sent, the same for the secondary use of an item that has one, and for an item that
    /// puts something down since when and where, for a Door Blocker since when.
    /// </param>
    /// <returns>The item object's content.</returns>
    public DynamicSubobjectContent ItemBeingUsedContent(WorldPlayer player, ulong itemObject, ulong itemClass, ItemUseState state)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<string, object?> values = new()
        {
            [$"{PropertyNames.BeingUsedData}.{PropertyNames.IsBeingUsed}"] = state.BeingUsed,
        };
        if (state.SecondaryBeingUsed is { } secondary)
        {
            values[$"{PropertyNames.SecondaryBeingUsedData}.{PropertyNames.IsBeingUsed}"] = secondary;
        }

        if (state.PutsDown || state.BarsDoor)
        {
            values[PropertyNames.StartDeploymentTimestamp] = state.Placing?.StartedAt ?? JumpMineDefaults.NotPlacing;
        }

        if (state.PutsDown)
        {
            values[PropertyNames.DeploymentRelativeLocation] = state.Placing?.Place.Location ?? default;
            values[PropertyNames.DeploymentRelativeRotation] = state.Placing is { } placing ? ArcHoverMath.FromRotator(placing.Place.Rotation) : Quaternion.Identity;
        }

        string layout = state.PutsDown ? ClassPaths.DeployableItem : state.BarsDoor ? ClassPaths.DoorBlockerItem : ClassPaths.ItemBase;
        return new DynamicSubobjectContent(itemObject, itemClass, Replication.Encode(layout, values, Objects([])), player.Pawn);
    }

    /// <summary>The class default a gameplay effect class is exported as.</summary>
    /// <param name="path">The effect's class path.</param>
    /// <returns>The effect's class.</returns>
    public static AbilityGrant EffectClass(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int dot = path.LastIndexOf('.');
        return dot > 0 ? new AbilityGrant(path[..dot], path[(dot + 1)..]) : throw new InvalidOperationException($"Effect class {path} has no package");
    }

    /// <summary>
    /// The health component's healing fields: the health a running heal over time heads for
    /// (<c>OngoingHealOverTimeTargetValue</c>) and the shield repair over time (<c>RepairOverTimeState</c>), each only
    /// when given. A started repair sends that it runs and the members that differ from the repair the client had before
    /// (or from their defaults before any); an ended one sends only that it no longer runs. The repair's owner is the
    /// character, which the client sets itself.
    /// </summary>
    /// <param name="healOverTimeTarget">The heal over time's target health, 0 once none runs; null leaves it unsent.</param>
    /// <param name="repair">The started repair; null leaves it unsent.</param>
    /// <param name="before">The repair the client had before, whose members it keeps; null before any.</param>
    /// <param name="repairEnded">Whether the repair ended.</param>
    /// <returns>The values by member path.</returns>
    public static Dictionary<string, object?> HealingHealthValues(double? healOverTimeTarget, ShieldRepairShown? repair, ShieldRepairShown? before,
        bool repairEnded)
    {
        Dictionary<string, object?> values = [];
        if (healOverTimeTarget is { } target)
        {
            values[PropertyNames.OngoingHealOverTimeTargetValue] = target;
        }

        const string RepairState = PropertyNames.RepairOverTimeState;
        if (repair is not null)
        {
            values[$"{RepairState}.{PropertyNames.IsActive}"] = true;
            Changed(PropertyNames.ArmorHealTargetValue, repair.TargetValue, before?.TargetValue ?? 0);
            Changed(PropertyNames.UsedItemAssetId, repair.UsedItemAssetId, before?.UsedItemAssetId ?? 0);
            Changed(PropertyNames.StartingArmorHealth, repair.StartingArmorHealth, before?.StartingArmorHealth ?? 0);
            Changed(PropertyNames.MaxArmorHealth, repair.MaxArmorHealth, before?.MaxArmorHealth ?? 0);
            Changed(PropertyNames.StartDateTime, repair.StartedAt, before?.StartedAt ?? default);
        }
        else if (repairEnded)
        {
            values[$"{RepairState}.{PropertyNames.IsActive}"] = false;
        }

        return values;

        void Changed<T>(string member, T value, T previous)
            where T : IEquatable<T>
        {
            if (!value.Equals(previous))
            {
                values[$"{RepairState}.{member}"] = value;
            }
        }
    }

    /// <summary>The health component content of <see cref="HealingHealthValues"/> alone.</summary>
    /// <param name="player">The player.</param>
    /// <param name="healOverTimeTarget">The heal over time's target health, 0 once none runs; null leaves it unsent.</param>
    /// <param name="repair">The started repair; null leaves it unsent.</param>
    /// <param name="before">The repair the client had before; null before any.</param>
    /// <param name="repairEnded">Whether the repair ended.</param>
    /// <returns>The health component's content.</returns>
    public StableSubobjectContent HealingHealthContent(WorldPlayer player, double? healOverTimeTarget, ShieldRepairShown? repair, ShieldRepairShown? before,
        bool repairEnded)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.Health, Replication.Encode(ClassPaths.HealthComponent,
            HealingHealthValues(healOverTimeTarget, repair, before, repairEnded), Objects([])));
    }

    /// <summary>
    /// The character's inventory playing an item's effect on its own (<c>MulticastPlaySeperateItemEffect</c>), as a
    /// completed healing item use does with its completion effect.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="effect">Export of the effect data asset (<see cref="WorldImports.ItemEffects"/>).</param>
    /// <param name="source">Where the effect plays.</param>
    /// <returns>The inventory component's content.</returns>
    public StableSubobjectContent ItemEffectCall(WorldPlayer player, ulong effect, ItemUseEffectPositionSource source)
    {
        ArgumentNullException.ThrowIfNull(player);
        string effectType = Replication.Catalog.Property(ItemUseProtocol.ItemEffectParameter).TypePath
            ?? throw new InvalidOperationException("The item effect parameter names no class");
        ActorContentBlock call = Replication.Calls(new Dictionary<ulong, string> { [effect] = effectType }).Call(ClassPaths.InventoryComponent,
            FunctionNames.MulticastPlaySeperateItemEffect, new Dictionary<string, object?>
            {
                [PropertyNames.Effect] = effect,
                [PropertyNames.PositionSource] = (ulong)source,
            }, RpcDirection.Multicast);
        return new StableSubobjectContent(player.Inventory, call);
    }

    /// <summary>The character playing its Cloud of Renewal healing cloud effect (<c>MulticastPlayHealingCloudEffect</c>).</summary>
    /// <param name="duration">Seconds the cloud effect lasts.</param>
    /// <returns>The pawn's content block.</returns>
    public ActorContentBlock HealingCloudEffectCall(double duration) => Replication.Calls(Objects([])).Call(
        PawnClass,
        FunctionNames.MulticastPlayHealingCloudEffect,
        new Dictionary<string, object?> { [PropertyNames.Duration] = duration },
        RpcDirection.Multicast);
}
