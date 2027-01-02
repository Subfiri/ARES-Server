using Ares.Raid.World.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>
/// A player's crafting, salvaging, repairs and unloading of guns during the raid as their own client asks for them. The client says when it
/// holds the craft button and names the recipe once the hold is complete: nothing is set aside before that, so letting go,
/// moving the materials away, being downed or leaving the raid in between costs and gives nothing. The calls are taken as
/// received and applied when the packet commits; what the other players see is published on
/// <see cref="RaidPlayer.FieldWork"/>.
/// </summary>
internal sealed class PlayerFieldWork
{
    // Calls taken in one packet at most; a client sends one at a time.
    private const int MaxCalls = 32;

    private List<FieldCall> _calls = [];
    private List<RepairReply> _replies = [];
    private double _craftingSince;

    private enum FieldCallKind
    {
        Start,
        Stop,
        Craft,
        Salvage,
        Repair,
        Unload,
    }

    /// <summary>
    /// Calls taken that changed nothing: an unknown recipe, one the player has not unlocked, too few materials or no room for
    /// the result, an item that is not there, that the client has not seen in that slot yet or that cannot be salvaged,
    /// repaired or unloaded, or a player who cannot act.
    /// </summary>
    public int Rejected { get; private set; }

    /// <summary>A copy for speculative packet processing.</summary>
    /// <returns>The copy.</returns>
    public PlayerFieldWork Copy()
    {
        PlayerFieldWork copy = (PlayerFieldWork)MemberwiseClone();
        copy._calls = [.. _calls];
        copy._replies = [.. _replies];
        return copy;
    }

    /// <summary>The client started or let go of the craft button (<c>ServerStartOrStopCrafting</c>).</summary>
    /// <param name="start">Whether it started.</param>
    public void StartOrStop(bool start) => Add(new FieldCall(start ? FieldCallKind.Start : FieldCallKind.Stop, 0, default));

    /// <summary>The client completed the craft of a recipe (<c>ServerCraftOffer</c>).</summary>
    /// <param name="offerId">The recipe's offer id.</param>
    public void Craft(long offerId) => Add(new FieldCall(FieldCallKind.Craft, offerId, default));

    /// <summary>The client salvages the item in a slot (<c>ServerSalvageItemInSlot</c>).</summary>
    /// <param name="slot">The slot.</param>
    public void Salvage(ItemContainerSlot slot) => Add(new FieldCall(FieldCallKind.Salvage, 0, slot));

    /// <summary>The client repairs the item in a slot (<c>ServerRepairItemInSlot</c>).</summary>
    /// <param name="slot">The slot.</param>
    public void Repair(ItemContainerSlot slot) => Add(new FieldCall(FieldCallKind.Repair, 0, slot));

    /// <summary>The client unloads the gun in a slot (<c>Server_UnloadAmmo</c>).</summary>
    /// <param name="slot">The slot.</param>
    public void Unload(ItemContainerSlot slot) => Add(new FieldCall(FieldCallKind.Unload, 0, slot));

    /// <summary>The repairs done since the last call, which the client is to be told of.</summary>
    /// <returns>The repairs, oldest first.</returns>
    public RepairReply[] TakeReplies()
    {
        RepairReply[] replies = [.. _replies];
        _replies.Clear();
        return replies;
    }

    /// <summary>
    /// Applies the calls taken since the last commit in order, each a complete change of the inventory or none, then ends a
    /// craft whose client went silent.
    /// </summary>
    /// <param name="member">The player.</param>
    /// <param name="rules">What raiders craft, salvage and repair.</param>
    /// <param name="frames">What the player's client was shown of its inventory.</param>
    /// <param name="able">Whether the player's character is in the raid and up.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>Whether the inventory changed.</returns>
    public bool Commit(RaidPlayer member, FieldWorkRules rules, PlayerPawnFrames frames, bool able, double now)
    {
        if (_calls.Count == 0 && !member.FieldWork.Crafting)
        {
            return false;
        }

        // A call names only a slot, and can arrive after a move or another call that put a different item there.
        (FieldCall Call, Guid? Item)[] calls = [.. _calls.Select(call => (call, call.Kind is FieldCallKind.Salvage or FieldCallKind.Repair or FieldCallKind.Unload
            ? member.Inventory.ItemMeant(call.Slot, frames.ContainersShown) : null))];
        _calls.Clear();
        if (!able)
        {
            Rejected += calls.Count(entry => entry.Call.Kind is not (FieldCallKind.Start or FieldCallKind.Stop));
            Stop(member);
            return false;
        }

        FieldWorkState before = member.FieldWork;
        bool unloaded = false;
        foreach ((FieldCall call, Guid? item) in calls)
        {
            FieldWorkState state = member.FieldWork;
            switch (call.Kind)
            {
                case FieldCallKind.Start when member.Skills.Has(GameNames.FieldWorkTags.UnlockCrafting):
                    _craftingSince = now;
                    member.PublishFieldWork(state with { Crafting = true });
                    break;
                case FieldCallKind.Stop:
                    Stop(member);
                    break;
                case FieldCallKind.Craft when rules.Recipe(call.Offer) is { } recipe && Unlocked(member, recipe) && member.Inventory.Craft(recipe):
                    member.PublishFieldWork(state with { Crafting = false, Crafted = state.Crafted + 1 });
                    foreach (ItemAssetAmount made in recipe.Rewards)
                    {
                        member.Tally.Add(PlayerStatEvents.FieldCraftedItem, made.GameAssetId, made.Amount);
                    }

                    break;
                case FieldCallKind.Craft:
                    Stop(member);
                    Rejected++;
                    break;
                case FieldCallKind.Salvage when item is { } id && member.Inventory.Salvage(id, asset => rules.Yield(asset, member.Skills.Has(GameNames.FieldWorkTags.ExpertScavenging))):
                    member.PublishFieldWork(state with { Salvaged = state.Salvaged + 1 });
                    break;
                case FieldCallKind.Repair when item is { } id && member.Skills.Has(GameNames.FieldWorkTags.FieldRepair)
                    && member.Inventory.Repair(id, asset => rules.Repair(asset, member.Loadout.Bonuses.Repair)) is { } durability:
                    _replies.Add(new RepairReply(call.Slot, durability));
                    member.PublishFieldWork(state with { Repaired = state.Repaired + 1 });
                    break;
                case FieldCallKind.Unload when item is { } id && member.Inventory.Unload(id):
                    unloaded = true;
                    break;
                default:
                    Rejected++;
                    break;
            }
        }

        if (member.FieldWork.Crafting && now - _craftingSince > rules.CraftTimeoutSeconds)
        {
            Stop(member);
        }

        return unloaded || member.FieldWork with { Crafting = before.Crafting } != before;
    }

    /// <summary>The player crafts no more, as the others see it.</summary>
    /// <param name="member">The player.</param>
    public static void Stop(RaidPlayer member)
    {
        if (member.FieldWork is { Crafting: true } state)
        {
            member.PublishFieldWork(state with { Crafting = false });
        }
    }

    // Whether the player has the skill that opens the crafting screen and all the recipe asks for: skills at their rank, or
    // recipe unlocks they brought.
    private static bool Unlocked(RaidPlayer member, FieldRecipe recipe) => member.Skills.Has(GameNames.FieldWorkTags.UnlockCrafting)
        && recipe.Requirements.All(needed => member.Loadout.RecipeUnlocks.Contains(needed.ItemGameAssetId)
            || member.Loadout.Skills.Any(skill => skill.SkillAssetId == needed.ItemGameAssetId && skill.Rank >= needed.Amount));

    private void Add(FieldCall call)
    {
        if (_calls.Count >= MaxCalls)
        {
            Rejected++;
            return;
        }

        _calls.Add(call);
    }

    // One call the client made, in the order received.
    private readonly record struct FieldCall(FieldCallKind Kind, long Offer, ItemContainerSlot Slot);
}

/// <summary>A repair the player's client is to be told of.</summary>
/// <param name="Slot">The slot the client named.</param>
/// <param name="Durability">The item's durability after it, as a fraction of its greatest.</param>
internal readonly record struct RepairReply(ItemContainerSlot Slot, double Durability);

/// <summary>What a character crafts, salvages and repairs, as every client that shows it plays it.</summary>
/// <param name="Crafting">Whether its player holds the craft button.</param>
/// <param name="Crafted">Crafts done so far.</param>
/// <param name="Salvaged">Items salvaged so far.</param>
/// <param name="Repaired">Repairs done so far.</param>
public sealed record FieldWorkState(bool Crafting, long Crafted, long Salvaged, long Repaired)
{
    /// <summary>Nothing yet.</summary>
    public static FieldWorkState None { get; } = new(false, 0, 0, 0);
}
