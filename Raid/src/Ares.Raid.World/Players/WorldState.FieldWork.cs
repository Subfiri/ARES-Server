using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The characters' crafting, salvaging and repairs: the exports of their components and what clients are shown of them.</summary>
public sealed partial class WorldState
{
    /// <summary>Exports naming the character's crafting and repair components.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports and the component ids.</returns>
    public (ObjectExports Exports, ulong[] Roots) FieldWorkExports(WorldPlayer player)
    {
        (ObjectExports crafting, ulong root) = FieldCraftingExports(player);
        return (new ObjectExports([
            .. crafting.Records.Values,
            new StableSubobjectExport(player.FieldRepair, player.Pawn, FieldWorkProtocol.RepairComponent, Replication.Catalog.Class(ClassPaths.FieldRepairComponent).Checksum),
        ]), [root, player.FieldRepair]);
    }

    /// <summary>Exports naming the character's crafting component, the only one other clients hear of.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports and the component id.</returns>
    public (ObjectExports Exports, ulong Root) FieldCraftingExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return (new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(player.FieldCrafting, player.Pawn, FieldWorkProtocol.CraftingComponent, Replication.Catalog.Class(ClassPaths.FieldCraftingComponent).Checksum),
        ]), player.FieldCrafting);
    }

    /// <summary>
    /// What a client is shown when a character's crafting, salvaging and repairs went from one state to another: whether it
    /// crafts, the success of a craft with its animation, and the sounds of salvaging and repairing.
    /// </summary>
    /// <param name="player">The character's player.</param>
    /// <param name="from">The state the client was shown last.</param>
    /// <param name="to">The state now.</param>
    /// <param name="craftingTag">The tag a character has while it crafts, for other clients; null for its own.</param>
    /// <returns>Writes the content of the character's channel.</returns>
    public Action<BitWriter> FieldWorkChange(WorldPlayer player, FieldWorkState from, FieldWorkState to, NetGameplayTag? craftingTag)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        List<Action<BitWriter>> blocks = [];
        if (from.Crafting != to.Crafting)
        {
            blocks.Add(new StableSubobjectContent(player.FieldCrafting, Replication.Encode(ClassPaths.FieldCraftingComponent, new Dictionary<string, object?>
            {
                [PropertyNames.CraftingState] = (ulong)(to.Crafting ? FieldCraftingState.InProgress : FieldCraftingState.Idle),
            }, Objects([]))).Write);
            if (craftingTag is { } tag)
            {
                blocks.Add((to.Crafting ? TagCountChange(player, [], [tag]) : TagCountChange(player, [tag], [])).Write);
            }
        }

        if (from.Crafted != to.Crafted)
        {
            blocks.Add(new StableSubobjectContent(player.FieldCrafting, Replication.Calls().Call(ClassPaths.FieldCraftingComponent,
                FunctionNames.MulticastOnCraftingSuccess, new Dictionary<string, object?>(), RpcDirection.Multicast)).Write);
            blocks.Add(PawnCall(FunctionNames.MulticastSendAnimEventNetworkedNonPredicted, new Dictionary<string, object?>
            {
                [PropertyNames.AnimEvent] = (ulong)PlayerAnimationEvent.FieldCraftingSuccessful,
                [PropertyNames.GameplayTag] = new GameplayTag(""),
            }));
        }

        if (from.Salvaged != to.Salvaged)
        {
            blocks.Add(PawnCall(FunctionNames.MulticastOnSimpleAction, new Dictionary<string, object?> { [PropertyNames.Action] = (ulong)SimpleAction.Salvaged }));
        }

        if (from.Repaired != to.Repaired)
        {
            blocks.Add(PawnCall(FunctionNames.MulticastOnSimpleAction, new Dictionary<string, object?> { [PropertyNames.Action] = (ulong)SimpleAction.Repaired }));
        }

        return writer => blocks.ForEach(block => block(writer));
    }

    /// <summary>Tells the character's own client that an item was repaired (<c>Client_OnRepairApplied</c>).</summary>
    /// <param name="player">The player.</param>
    /// <param name="slot">The item's slot, as the client named it.</param>
    /// <param name="durability">The item's durability after it, as a fraction of its greatest.</param>
    /// <returns>The repair component's content.</returns>
    public StableSubobjectContent RepairApplied(WorldPlayer player, ItemContainerSlot slot, double durability)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.FieldRepair, Replication.Calls().Call(ClassPaths.FieldRepairComponent, FunctionNames.ClientOnRepairApplied,
            new Dictionary<string, object?>
            {
                [PropertyNames.Slot] = new Dictionary<string, object?>
                {
                    [PropertyNames.Parent] = new Dictionary<string, object?> { [PropertyNames.Id] = slot.Parent.Id, [PropertyNames.Revision] = slot.Parent.Revision },
                    [PropertyNames.SlotIndex] = slot.Index,
                },
                [PropertyNames.NewDurability] = durability,
            }, RpcDirection.Client));
    }

    private Action<BitWriter> PawnCall(string function, Dictionary<string, object?> parameters) =>
        Replication.Calls().Call(PawnClass, function, parameters, RpcDirection.Multicast).Write;
}
