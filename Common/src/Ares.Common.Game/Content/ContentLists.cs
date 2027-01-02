using System.Collections.Frozen;

namespace Ares.Common.Game.Content;

/// <summary>
/// How a changes file changes each list of one content file. A list with a key changes entry by entry: the key is the member that tells its
/// entries apart. Any other list is replaced whole: prices and packages, places, tags, curves and weighted groups, which only make sense together.
/// </summary>
/// <remarks>
/// A list is named by its path: <c>$</c> is the file, <c>[]</c> any entry of a list and <c>*</c> any member of an object whose member names are
/// data, such as ARC types. Lists inside a list that is replaced whole need no line of their own.
/// </remarks>
internal sealed class ContentLists
{
    private const string Whole = "whole";
    private const string AnyArc = $"{AresContent.ArcsFolder}/";
    private const string AnyMap = $"{AresContent.MapsFolder}/";

    // An offer as the traders and the Envoys sell it: a price or a package is replaced as one.
    private const string Offer = """
        requiredItems                   whole
        costPackage.costItems           whole
        cost.itemAmounts                whole
        cost.itemIds                    whole
        cost.itemTags                   whole
        rewardPackage.rewardedItems     whole
        rewardPackage.randomRewards.pools   whole
        """;

    // The definition of an item the game reads from its backend, with its upgrade.
    private const string Definition = """
        tags                                        whole
        groupIDs                                    whole
        slotConfig.slotAssetIDs                     whole
        slotConfig.allowedSlotAssetIds              whole
        recycle.rewardedItems                       whole
        upgrade.costPackage.costItems               whole
        upgrade.cost.itemAmounts                    whole
        upgrade.cost.itemIds                        whole
        upgrade.cost.itemTags                       whole
        upgrade.requirements.itemRequirements       whole
        upgrade.requirements.projecRequirements     whole
        """;

    // The definition of a quest or feat, with its goals.
    private const string Quest = """
        tags                                            whole
        mapIds                                          whole
        questEdges                                      whole
        acceptRewardPackage.rewardedItems               whole
        completeRewardPackage.rewardedItems             whole
        optionalsCompleteRewardPackage.rewardedItems    whole
        questObjectiveNodes                             gameAssetId
        questObjectiveNodes[].childGameAssetIds         whole
        questObjectiveNodes[].action.mapIds             whole
        questObjectiveNodes[].action.parameters         name
        """;

    private static readonly ContentLists s_none = new("");

    private static readonly FrozenDictionary<string, ContentLists> s_files = new Dictionary<string, ContentLists>
    {
        [AresContent.StashFile] = new("""
            $.expeditionContainers  whole
            $.definitions           gameAssetId
            """, ("$.definitions[]", Definition)),
        [AresContent.LoadoutFile] = new("$.definitions gameAssetId", ("$.definitions[]", Definition)),
        [AresContent.WorkshopFile] = new("""
            $.startingStations  whole
            $.stationOrder      whole
            $.currencies        whole
            $.definitions       gameAssetId
            """, ("$.definitions[]", Definition)),
        [AresContent.UnlockItemsFile] = new("$ gameAssetId", ("$[]", Definition)),
        [AresContent.RecipeUnlocksFile] = new("$ gameAssetId", ("$[]", Definition)),
        [AresContent.TraderOffersFile] = new("$ offerId", ("$[]", Offer)),
        [AresContent.EnvoyOffersFile] = new("""
            $.weeks             name
            $.weeks[].offers    offerId
            """, ("$.weeks[].offers[]", Offer)),
        [AresContent.WorkshopOffersFile] = new("""
            $                           name
            $[].offers                  offerId
            $[].offers[].cost           whole
            $[].offers[].rewards        whole
            $[].offers[].requiredItems  whole
            """),
        [AresContent.OutpostFile] = new("""
            $.levels            rooms
            $.levels[].rewards  whole
            $.definitions       gameAssetId
            """, ("$.definitions[]", Definition), ("$.moveIn", Offer)),
        [AresContent.OutpostOffersFile] = new("""
            $                           name
            $[].offers                  offerId
            $[].offers[].cost           whole
            $[].offers[].rewards        whole
            $[].offers[].requiredItems  whole
            """),
        [AresContent.SkinOffersFile] = new("""
            $                           name
            $[].offers                  offerId
            $[].offers[].cost           whole
            $[].offers[].rewards        whole
            $[].offers[].requiredItems  whole
            """),
        [AresContent.FieldCraftingFile] = new("""
            $.recipes                   offerId
            $.recipes[].cost            whole
            $.recipes[].rewards         whole
            $.recipes[].requiredItems   whole
            """),
        [AresContent.FieldSalvageFile] = new("""
            $.items             offerId
            $.items[].outputs   whole
            """),
        [AresContent.ScrappyFile] = new("""
            $.levels                    gameAssetId
            $.levels[].upgradeCost      whole
            $.levels[].finds            offerId
            $.levels[].finds[].items    whole
            $.foods                     offerId
            $.foods[].items             whole
            $.foods[].extras            gameAssetId
            """),
        [AresContent.RecyclingFile] = new("""
            $               gameAssetId
            $[].outputs     whole
            """),
        [AresContent.ItemRepairsFile] = new("""
            $           gameAssetId
            $[].cost    whole
            """),
        [AresContent.ItemUpgradesFile] = new("""
            $                           gameAssetId
            $[].upgrades                nextItemGameAssetId
            $[].upgrades[].cost         whole
            $[].upgrades[].requirements whole
            """),
        [AresContent.FreeLoadoutFile] = new("$.kits whole"),
        [AresContent.SkillTreeFile] = new("""
            $.tree.rootNodeIds                                      whole
            $.tree.nodes                                            nodeId
            $.tree.nodes[].childNodeIds                             whole
            $.tree.nodes[].parentNodeIds                            whole
            $.tree.groups                                           groupId
            $.tree.groups[].nodeIds                                 whole
            $.tree.groups[].minTotalInvestmentOverridePerUnlock     whole
            """),
        [AresContent.QuestsFile] = new("$ gameAssetId", ("$[]", Quest)),
        [AresContent.FeatsFile] = new("""
            $.currencies    whole
            $.feats         gameAssetId
            $.milestones    gameAssetId
            """, ("$.feats[]", Quest), ("$.milestones[]", Quest)),
        [AresContent.RewardPassesFile] = new("""
            $.items                                 gameAssetId
            $.passes                                battlePassId
            $.passes[].pages                        pageId
            $.passes[].pages[].entries              entryId
            $.passes[].pages[].entries[].rewards    whole
            $.passes[].pages[].entries[].shown      whole
            """, ("$.items[]", Definition)),
        [AresContent.StoreFile] = new("""
            $.products                              productId
            $.products[].rewards                    whole
            $.products[].bundle                     whole
            $.views                                 viewId
            $.views[].sections                      sectionId
            $.views[].sections[].entries            entryId
            """),
        [AresContent.TrialsFile] = new("""
            $.rewards.*             whole
            $.seasons               id
            $.seasons[].windows     id
            $.ranks                 id
            $.ranks[].shares        whole
            $.ranks[].rewards       whole
            $.trials                id
            $.trials[].mapIds       whole
            $.trials[].stars        whole
            """, ("$.unlockItem", Definition)),
        [AresContent.ProjectsFile] = new("""
            $.projects                                                      id
            $.projects[].requirements.itemRequirements                      whole
            $.projects[].requirements.projecRequirements                    whole
            $.projects[].rewards.rewardedItems                              whole
            $.projects[].phases                                             id
            $.projects[].phases[].steps                                     id
            $.projects[].phases[].steps[].rewardPackage.rewardedItems       whole
            $.projects[].phases[].steps[].goals                             id
            $.projects[].phases[].steps[].goals[].targetIds                 whole
            $.projects[].phases[].steps[].goals[].targetTags                whole
            $.projects[].phases[].steps[].goals[].rewardPackage.rewardedItems whole
            $.quests                                                        gameAssetId
            """, ("$.quests[]", Quest)),
        [AresContent.ExpeditionsFile] = new("""
            $.currencies        whole
            $.windows           id
            $.buffs             whole
            $.takes.currencies  whole
            """, ("$.unlockItem", Definition)),
        [AresContent.EventsFile] = new("""
            $.events                    name
            $.events[].rewardPasses     whole
            $.events[].projects         whole
            """),
        [AresContent.CodexFile] = new("""
            $.categories                                                                                       id
            $.categories[].subCategories                                                                       id
            $.categories[].subCategories[].entries                                                             id
            $.categories[].subCategories[].entries[].mediaAssetIds                                             whole
            $.categories[].subCategories[].entries[].relatedEntries                                            whole
            $.categories[].subCategories[].entries[].blocks                                                    id
            $.categories[].subCategories[].entries[].blocks[].textEntries                                      id
            $.categories[].subCategories[].entries[].blocks[].textEntries[].unlockObjective.parameters         name
            """),
        [AresContent.ExperienceFile] = new("$.levels whole"),
        [AresContent.CosmeticSeedFile] = new("$.owned whole"),
        [AresContent.CarryingFile] = new("$.leftOut whole"),
        [AresContent.DownedFlareFile] = new("""
            $.verticalSpeeds    whole
            $.sideSpeedShares   whole
            """),
        [AresContent.LootSpawnFile] = new("""
            $.spawnerClasses    whole
            $.allBuriedLoot     whole
            """),
        [AresContent.LootContentsFile] = new("""
            $.excludedDropTags              whole
            $.tiers                         name
            $.targetStacks                  whole
            $.tablePools                    name
            $.tablePools[].tables           whole
            $.extraStack.entries            whole
            $.typePools                     name
            $.typePools[].classes           whole
            $.typePools[].tags              whole
            $.typePools[].entries           whole
            $.profiles                      name
            $.profiles[].only               whole
            $.profiles[].weights            whole
            $.profiles[].add                whole
            $.profiles[].extraStack.entries whole
            $.looseItems.tables             whole
            $.looseItems.pools              name
            $.looseItems.pools[].tags       whole
            $.looseItems.pools[].entries    whole
            """),
        [AresContent.LootRulesFile] = new("""
            $.rules                 name
            $.rules[].tags          whole
            $.rules[].containers    whole
            $.rules[].loot.items    whole
            """),
        [AresContent.ArcLootFile] = new("""
            $.default.guaranteed            item
            $.default.extra                 item
            $.arcs.*.guaranteed             item
            $.arcs.*.extra                  item
            $.arcs.*.otherParts.guaranteed  item
            $.arcs.*.otherParts.extra       item
            """),
        [AresContent.MapConditionsFile] = new("""
            $.placeholders          whole
            $.maps.*.regular        whole
            $.maps.*.optional       whole
            $.maps.*.offRotation    whole
            """),
        [AnyArc] = new("""
            $.awareness.sight.gains                             whole
            $.movement.probeAngles                              whole
            $.movement.engagement.probeAngles                   whole
            $.movement.engagement.vantageRadii                  whole
            $.movement.engagement.vantageHeights                whole
            $.movement.physics.centerOfMass                     whole
            $.movement.physics.inertia                          whole
            $.movement.physics.corners                          whole
            $.movement.physics.wreckCorners                     whole
            $.movement.physics.thrusters                      whole
            $.movement.physics.thrusterBones                    whole
            $.movement.physics.brokenThrusterSpeedMultipliers   whole
            $.rolling.slopeFactors                              whole
            $.crawling.brokenThrusterMultipliers                whole
            $.crawling.tilt.thrusters                           whole
            $.crawling.tilt.lostThrusterLeans                   whole
            $.floating.landing.curve                            whole
            $.floating.takeoff.curve                            whole
            $.walking.stance                                    bone
            $.walking.strides                                   whole
            $.walking.climbs                                    whole
            $.walking.limps                                     whole
            $.walking.maneuvers.targetHeights                   whole
            $.staggers                                          whole
            $.shockwaves                                        capability
            $.lasers.grenades                                   whole
            $.lasers.choices                                    capability
            $.lasers.choices[].scores                           whole
            $.lasers.deadEye.scores                             whole
            $.reinforcement.arrival.groups                      whole
            $.backup.calls.*.groups                             whole
            $.backup.calls.*.farGroups                          whole
            """),
        [AnyMap] = new("""
            $               id
            $[].location    whole
            $[].routes      whole
            $[].posts       whole
            """),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private readonly FrozenDictionary<string, string> _keys;
    private readonly FrozenSet<string> _named;

    // Lines of a list and its key or "whole"; the lines of a part name the lists of every entry of one list.
    private ContentLists(string lists, params (string Entry, string Lists)[] parts)
    {
        _keys = Lines(lists).Concat(parts.SelectMany(part => Lines(part.Lists).Select(line => line with { List = $"{part.Entry}.{line.List}" })))
            .ToFrozenDictionary(line => line.List, line => line.Key, StringComparer.Ordinal);
        _named = _keys.Keys.Where(list => list.Contains(".*", StringComparison.Ordinal))
            .Select(list => list[..list.IndexOf(".*", StringComparison.Ordinal)]).ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>The lists of a content file.</summary>
    /// <param name="file">Its path in the content folder.</param>
    public static ContentLists Of(string file) =>
        s_files.GetValueOrDefault(file.StartsWith(AnyArc, StringComparison.Ordinal) ? AnyArc : file.StartsWith(AnyMap, StringComparison.Ordinal) ? AnyMap : file, s_none);

    /// <summary>Whether <paramref name="list"/> is declared, with a key or as whole.</summary>
    public bool Declares(string list) => _keys.ContainsKey(list);

    /// <summary>The member that tells the entries of <paramref name="list"/> apart, or null when it is replaced whole.</summary>
    public string? Key(string list) => _keys.GetValueOrDefault(list) is { } key and not Whole ? key : null;

    /// <summary>The path of the member <paramref name="name"/> of the object at <paramref name="path"/>.</summary>
    public string Member(string path, string name) => _named.Contains(path) ? $"{path}.*" : $"{path}.{name}";

    private static IEnumerable<(string List, string Key)> Lines(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(parts => (parts[0], parts[1]));
}
