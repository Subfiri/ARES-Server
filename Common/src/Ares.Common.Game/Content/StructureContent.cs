using System.Collections.ObjectModel;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Content;

/// <summary>
/// The stash structure of <see cref="AresContent.StashFile"/>: the stash slot and the chain of container tiers, and the
/// Bonus stash and the Expedition stash with their own slots and containers, whose slots count as stash slots too.
/// </summary>
public sealed class StashContent
{
    internal StashContent(StashDocument file, Func<string, AresContentException> invalid)
    {
        SlotAssetId = file.SlotAssetId;
        FirstContainerAssetId = file.FirstContainerAssetId;
        BonusSlotAssetId = file.BonusSlotAssetId;
        FirstBonusContainerAssetId = file.FirstBonusContainerAssetId;
        Definitions = file.Definitions;
        Dictionary<long, ItemDescription> byAsset = Index(file.Definitions, invalid);
        Tiers = Chain(byAsset, SlotAssetId, FirstContainerAssetId, "stashSlot", "stash tier", invalid,
            (tier, cost) => cost is ItemAmountsOfferCost { ItemAmounts: [_] } ? null : $"the upgrade of stash tier {tier} must cost one item amount (the coin price)");
        BonusTiers = Chain(byAsset, BonusSlotAssetId, FirstBonusContainerAssetId, "bonusStashSlot", "Bonus stash tier", invalid,
            (tier, cost) => cost is ItemScrapValueOfferCost { ItemIds.Count: > 0 } or ItemScrapValueOfferCost { ItemTags.Count: > 0 } ? null
                : $"the upgrade of Bonus stash tier {tier} must cost a scrap value in accepted items (itemIds or itemTags)");
        if (BonusSlotAssetId == SlotAssetId || Tiers.Any(tier => BonusTiers.Any(bonus => bonus.GameAssetId == tier.GameAssetId)))
        {
            throw invalid("the Bonus stash must have its own slot and container tiers");
        }

        ExpeditionSlotAssetId = file.ExpeditionSlotAssetId;
        ExpeditionTiers = Departures(byAsset, file, invalid);
        if (ExpeditionTiers.IntersectBy(Tiers.Concat(BonusTiers).Select(tier => tier.GameAssetId), tier => tier.GameAssetId).FirstOrDefault() is { } shared)
        {
            throw invalid($"Expedition stash container {shared.GameAssetId} is a tier of another stash too");
        }
    }

    /// <summary>The stash slot, the root holding the owned container tier.</summary>
    public long SlotAssetId { get; }

    /// <summary>The container tier a new stash starts with.</summary>
    public long FirstContainerAssetId { get; }

    /// <summary>The stash slots, every container tier and their content slot, in serving order.</summary>
    public IReadOnlyList<ItemDescription> Definitions { get; }

    /// <summary>The container tiers from the first, each upgraded into the next.</summary>
    public IReadOnlyList<ItemDescription> Tiers { get; }

    /// <summary>The Bonus stash slot, the root holding the owned Bonus container tier.</summary>
    public long BonusSlotAssetId { get; }

    /// <summary>The Bonus container tier every stash starts with.</summary>
    public long FirstBonusContainerAssetId { get; }

    /// <summary>The Bonus container tiers from the first, each upgraded into the next.</summary>
    public IReadOnlyList<ItemDescription> BonusTiers { get; }

    /// <summary>The Expedition stash slot, the root holding the container of the player's departures; null for none.</summary>
    public long? ExpeditionSlotAssetId { get; }

    /// <summary>The Expedition stash container of the first departure and of each one after it; the last one stays.</summary>
    public IReadOnlyList<ItemDescription> ExpeditionTiers { get; }

    // The containers of the Expedition stash. Nobody buys them, so the file names them in order; each has at least the slots of the one before.
    private static ReadOnlyCollection<ItemDescription> Departures(Dictionary<long, ItemDescription> byAsset, StashDocument file, Func<string, AresContentException> invalid)
    {
        if (file.ExpeditionSlotAssetId is not { } slot)
        {
            return file.ExpeditionContainerAssetIds is not [_, ..] ? ReadOnlyCollection<ItemDescription>.Empty : throw invalid("expeditionContainers needs an expeditionStashSlot");
        }

        if (!byAsset.TryGetValue(slot, out ItemDescription? root) || root.SlotConfig is not SingleItemSlot { IsRequired: false } single || slot == file.SlotAssetId || slot == file.BonusSlotAssetId)
        {
            throw invalid($"expeditionStashSlot {slot} must be defined as a single slot of its own that is not required");
        }

        List<ItemDescription> tiers = [];
        long slots = 0;
        foreach (long tier in file.ExpeditionContainerAssetIds ?? [])
        {
            if (!byAsset.TryGetValue(tier, out ItemDescription? container) || container.SlotConfig is not ItemSlotArray array
                || !single.AllowedSlotAssetIds.Contains(tier) || array.NumberOfSlots < slots || tiers.Contains(container))
            {
                throw invalid($"Expedition stash container {tier} must be defined once as a slot array that expeditionStashSlot allows, with at least the slots of the one before");
            }

            tiers.Add(container);
            slots = array.NumberOfSlots;
        }

        return tiers.AsReadOnly();
    }

    // The container tiers a slot holds, from the first, following each tier's upgrade; costCheck names what is wrong with
    // an upgrade's cost, or returns null when the cost fits.
    private static ReadOnlyCollection<ItemDescription> Chain(Dictionary<long, ItemDescription> byAsset, long slotAssetId, long first, string slotMember,
        string tierName, Func<string, AresContentException> invalid, Func<long, OfferCost, string?> costCheck)
    {
        if (!byAsset.TryGetValue(slotAssetId, out ItemDescription? slot) || slot.SlotConfig is not SingleItemSlot { IsRequired: true } single)
        {
            throw invalid($"{slotMember} {slotAssetId} must be defined as a required single slot");
        }

        List<ItemDescription> tiers = [];
        for (long tier = first; tier != 0;)
        {
            if (!byAsset.TryGetValue(tier, out ItemDescription? container) || container.SlotConfig is not ItemSlotArray
                || !single.AllowedSlotAssetIds.Contains(tier) || tiers.Any(earlier => earlier.GameAssetId == tier))
            {
                throw invalid($"{tierName} {tier} must be defined once in the chain as a slot array that {slotMember} allows");
            }

            tiers.Add(container);
            if (container.Upgrade is not { NextItemGameAssetId: not 0 } upgrade)
            {
                break;
            }

            if (costCheck(tier, upgrade.Cost) is { } problem)
            {
                throw invalid(problem);
            }

            tier = upgrade.NextItemGameAssetId;
        }

        return tiers.AsReadOnly();
    }

    internal static Dictionary<long, ItemDescription> Index(IReadOnlyList<ItemDescription> definitions, Func<string, AresContentException> invalid)
    {
        Dictionary<long, ItemDescription> byAsset = [];
        foreach (ItemDescription definition in definitions)
        {
            if (!byAsset.TryAdd(definition.GameAssetId, definition))
            {
                throw invalid($"defines {definition.GameAssetId} twice");
            }
        }

        return byAsset;
    }
}

/// <summary>The loadout structure of <see cref="AresContent.LoadoutFile"/>: the frame slot, the standard frame and its equipment places.</summary>
public sealed class LoadoutContent
{
    internal LoadoutContent(LoadoutDocument file, Func<string, AresContentException> invalid)
    {
        FrameSlotAssetId = file.FrameSlotAssetId;
        StandardFrameAssetId = file.StandardFrameAssetId;
        Branches = file.Branches;
        Definitions = file.Definitions;
        Dictionary<long, ItemDescription> byAsset = StashContent.Index(file.Definitions, invalid);
        if (!byAsset.ContainsKey(FrameSlotAssetId))
        {
            throw invalid($"frameSlot {FrameSlotAssetId} must be defined");
        }

        if (!byAsset.TryGetValue(StandardFrameAssetId, out ItemDescription? frame) || frame.SlotConfig is not StructuralItemSlots structure)
        {
            throw invalid($"standardFrame {StandardFrameAssetId} must be defined as a structure of branches");
        }

        long[] named = [.. Branches.All];
        if (!named.All(structure.SlotAssetIds.Contains) || named.Distinct().Count() != named.Length)
        {
            throw invalid($"each of the branches must be a different branch of standardFrame {StandardFrameAssetId}");
        }

        FrameBranches = new ReadOnlyCollection<long>([.. structure.SlotAssetIds]);
    }

    /// <summary>The loadout root holding the selected frame.</summary>
    public long FrameSlotAssetId { get; }

    /// <summary>The frame selected without an augment.</summary>
    public long StandardFrameAssetId { get; }

    /// <summary>The standard frame's branch of each equipment place.</summary>
    public LoadoutBranches Branches { get; }

    /// <summary>Every branch of the standard frame, in frame order.</summary>
    public IReadOnlyList<long> FrameBranches { get; }

    /// <summary>The frame slot, the standard frame and its branches, containers and slots, in serving order.</summary>
    public IReadOnlyList<ItemDescription> Definitions { get; }
}
