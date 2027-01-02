using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Collision;
using Ares.GameDataExtract.Cosmetics;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Loot;
using Ares.GameDataExtract.Movement;
using Ares.GameDataExtract.Output;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Profiles;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Experience;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Skills;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract;

/// <summary>
/// The global tables, which belong to no map (see <see cref="GameTables"/>): items, cosmetics, emotes, experience, ARCs,
/// movement and loot definitions.
/// </summary>
internal sealed record GlobalExtraction
{
    public required IReadOnlyList<string> GameplayTags { get; init; }

    public required MovementData Movement { get; init; }

    public required LootDefinitionData Loot { get; init; }

    /// <summary>The shapes of what comes down during raids.</summary>
    private MapCollision? Arrivals { get; init; }

    private GameAssetTables? Assets { get; init; }

    public required TimeSpan ReadTime { get; init; }

    /// <summary>The ARCs that walk on legs; none when the gameplay assets were not read.</summary>
    public IReadOnlyList<ArcWalker> ArcWalkers => Assets?.ArcWalkers ?? [];

    /// <summary>Reads the tables.</summary>
    /// <param name="archive">The game's archives.</param>
    /// <param name="registry">The asset registry.</param>
    /// <param name="profiles">The collision profiles.</param>
    /// <param name="layouts">The script layouts cooked blocks are read by.</param>
    /// <param name="gameplayTags">The network gameplay tag list.</param>
    /// <param name="maps">What the maps bring: their container classes and extraction animations.</param>
    /// <param name="scenarios">The matchmaking scenario name of each location tag; not used without <paramref name="gameAssetTables"/>.</param>
    /// <param name="gameAssetTables">Whether to read the tables that need the game's whole item catalogue and its gameplay assets.</param>
    /// <returns>The tables.</returns>
    /// <exception cref="InvalidDataException">An asset is missing or does not decode.</exception>
    public static GlobalExtraction Read(GameArchive archive, AssetRegistry registry, CollisionProfiles profiles, ScriptLayouts layouts,
        IReadOnlyList<string> gameplayTags, IReadOnlyList<MapContribution> maps, IReadOnlyDictionary<string, string> scenarios, bool gameAssetTables)
    {
        long start = Stopwatch.GetTimestamp();
        PackageCache packages = PackageCache.FromArchive(archive);
        LootDefinitionData loot = LootDefinitionExtractor.Extract(packages, registry, layouts, maps.SelectMany(map => map.ContainerClasses));
        GameAssetTables? assets = gameAssetTables ? ReadAssets(packages, registry, layouts, loot, maps, scenarios) : null;
        return new GlobalExtraction
        {
            GameplayTags = gameplayTags,
            Movement = MovementExtractor.Extract(packages),
            Loot = loot,
            Arrivals = assets is null ? null
                : CollisionExtractor.ExtractArrivals(packages, profiles, layouts, assets.MapConditions.Select(round => round.Frigate?.Level).OfType<string>().Distinct()),
            Assets = assets,
            ReadTime = Stopwatch.GetElapsedTime(start),
        };
    }

    /// <summary>Writes the tables.</summary>
    /// <param name="writer">The game data writer.</param>
    public void Write(GameDataWriter writer)
    {
        GameDataJsonContext json = GameDataJsonContext.Default;
        writer.WriteTable(GameTables.GameplayTags, GameplayTags, json.String);
        WriteMovement(writer);
        writer.WriteTable(GameTables.LootContainerTypes, Loot.ContainerTypes, json.LootContainerType);
        writer.WriteTable(GameTables.LootContainerClasses, Loot.ContainerClasses, json.LootContainerClass);
        writer.WriteTable(GameTables.StaticValueLootTables, Loot.ValueTables, json.StaticValueLootTable);
        writer.WriteTable(GameTables.SkillLootTables, Loot.SkillTables, json.SkillLootTable);
        writer.WriteTable(GameTables.BreachItemLists, Loot.BreachItemLists, json.BreachItemList);
        if (Arrivals is not null)
        {
            writer.WriteFile(GameDataFiles.ArrivalCollision, stream => MapCollisionFile.Write(stream, Arrivals));
        }

        if (Assets is not null)
        {
            WriteAssets(writer, Assets);
        }
    }

    private static void WriteAssets(GameDataWriter writer, GameAssetTables assets)
    {
        GameDataJsonContext json = GameDataJsonContext.Default;
        WriteItems(writer, assets.Items);
        writer.WriteTable(GameTables.ArcDamageModels, assets.ArcDamage, json.ArcDamageModel);
        writer.WriteTable(GameTables.ArcWeapons, assets.ArcWeapons.Sets, json.ArcWeaponSet);
        writer.WriteTable(GameTables.ArcExplosions, assets.ArcExplosions.Sets, json.ArcExplosionSet);
        writer.WriteTable(GameTables.ArcFlames, assets.ArcFlames.Sets, json.ArcFlameSet);
        writer.WriteTable(GameTables.ArcLasers, assets.ArcLasers.Sets, json.ArcLaserSet);
        writer.WriteTable(GameTables.ArcRams, assets.ArcRams.Sets, json.ArcRamSet);
        writer.WriteTable(GameTables.ArcJumps, assets.ArcJumps.Sets, json.ArcJumpSet);
        writer.WriteTable(GameTables.ArcShrapnel, assets.ArcShrapnel.Sets, json.ArcShrapnelSet);
        writer.WriteTable(GameTables.ArcHazards, assets.ArcHazards.Sets, json.ArcHazardSet);
        writer.WriteTable(GameTables.EnemyTables, assets.EnemyTables, json.EnemyTable);
        writer.WriteTable(GameTables.ArcWalkers, assets.ArcWalkers, json.ArcWalker);
        writer.WriteTable(GameTables.ArcSpawnCosts, assets.ArcSpawnCosts, json.ArcSpawnCost);
        writer.WriteTable(GameTables.Cosmetics, assets.Cosmetics, json.CosmeticItem);
        writer.WriteTable(GameTables.Emotes, [assets.Emotes], json.EmoteTable);
        writer.WriteTable(GameTables.PlayerHealth, [assets.PlayerHealth], json.PlayerHealthDefinition);
        writer.WriteTable(GameTables.PlayerDowned, [assets.PlayerDowned], json.PlayerDownedDefinition);
        writer.WriteTable(GameTables.ExperienceAssets, [assets.Experience], json.ExperienceAssets);
        writer.WriteTable(GameTables.CharacterSkills, assets.Skills, json.CharacterSkillDefinition);
        writer.WriteTable(GameTables.Carryables, assets.Carryables, json.CarryableDefinition);
        writer.WriteTable(GameTables.CrashedArcs, assets.CrashedArcs, json.CrashedArc);
        writer.WriteTable(GameTables.LandedProbes, assets.LandedProbes, json.LandedProbe);
        writer.WriteTable(GameTables.PingInfos, assets.PingInfos, json.PingInfo);
        writer.WriteTable(GameTables.QuestTargets, assets.QuestTargets, json.QuestTarget);
        writer.WriteTable(GameTables.QuestEnemies, assets.QuestEnemies, json.QuestEnemy);
        writer.WriteTable(GameTables.QuestClasses, assets.QuestClasses, json.QuestClass);
        writer.WriteTable(GameTables.RaidMaps, assets.RaidMaps, json.RaidMap);
        writer.WriteTable(GameTables.MapConditions, assets.MapConditions, json.RoundConfiguration);
        writer.WriteTable(GameTables.ZiplineDefaults, [assets.ZiplineDefaults], json.ZiplineLineDefaults);
        writer.WriteTable(GameTables.InteractionAnimationContainers, assets.Animations.Containers, json.InteractionAnimationContainer);
        writer.WriteTable(GameTables.TaggedInteractionAnimationContainers, assets.Animations.TagBased, json.TaggedInteractionAnimationContainer);
        writer.WriteTable(GameTables.InteractNodeContainers, assets.Animations.NodeContainers, json.InteractNodeContainer);
        writer.WriteTable(GameTables.DeathAnimations, [assets.DeathAnimations], json.DeathAnimationTable);
    }

    /// <summary>Prints what was read and what could not be decoded.</summary>
    /// <param name="output">Standard output.</param>
    public void Describe(TextWriter output)
    {
        output.WriteLine("Global tables:");
        if (Assets is not null)
        {
            ItemTables items = Assets.Items;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Item tables: {items.UsableItems.Length:N0} usable items, {items.ItemValues.Length:N0} item values, {items.WorldItemList.Length:N0} world item classes, {items.Firearms.Length:N0} firearms, {items.WeaponMods.Length:N0} weapon mods, {items.Shields.Length:N0} shields, {items.HealingItems.Length:N0} healing items, {items.JumpMines.Length:N0} mines, {items.Barricades.Length:N0} barricades, {items.DeployableZiplines.Length:N0} ziplines, {items.Throwables.Length:N0} throwables, {items.Augments.Length:N0} augments, {items.LoadoutFrames.Length:N0} loadout frames, {Assets.Cosmetics.Length:N0} cosmetic items, {Assets.Emotes.Emotes.Count:N0} emotes, {Assets.Skills.Length:N0} character skills, {Assets.Carryables.Length:N0} classes of carried objects, {Assets.MapConditions.Length:N0} map conditions"));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"ARC tables: {Assets.ArcDamage.Length:N0} damage models, {Assets.ArcWeapons.Sets.Length:N0} weapon sets, {Assets.EnemyTables.Length:N0} enemy tables, {Assets.ArcSpawnCosts.Length:N0} spawn costs"));
            foreach (SkippedArcCapability skipped in Assets.ArcWeapons.Skipped.Concat(Assets.ArcExplosions.Skipped).Concat(Assets.ArcFlames.Skipped)
                .Concat(Assets.ArcLasers.Skipped).Concat(Assets.ArcRams.Skipped).Concat(Assets.ArcShrapnel.Skipped).Concat(Assets.ArcJumps.Skipped)
                .Concat(Assets.ArcHazards.Skipped))
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"ARC capability not extracted: {skipped.ArcClass} capability {skipped.Id} ({skipped.Name}): {skipped.Reason}"));
            }

            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Interaction animation tables: {Assets.Animations.Containers.Length:N0} containers ({Assets.Animations.Containers.Count(container => container.Alignment != InteractionAlignment.None):N0} aligned), {Assets.Animations.TagBased.Length:N0} tag-based entries"));
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Movement tables: {Movement.DodgeRolls.Count} dodge rolls, {Movement.VaultDefinitions.Count} vault definition sets, {Movement.HeavyLanding.Heavy.Count + Movement.HeavyLanding.Recovery.Count} landing levels, {Movement.Knockbacks.Count} knockback levels,{Movement.GraphStateTags.Count} graph tags, {Movement.CharacterGraph.Count} graph nodes, {Movement.SprintBurstCurve.Count} sprint curve keys"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Gameplay tags: {GameplayTags.Count:N0} in the network tag list"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Loot tables: {Loot.ContainerTypes.Length:N0} container types, {Loot.ContainerClasses.Length:N0} container classes, {Loot.ValueTables.Length:N0} value loot tables, {Loot.SkillTables.Length:N0} skill loot tables"));
        foreach ((string classPath, string reason) in Loot.UndecodedClasses)
        {
            output.WriteLine($"Container class not decoded: {classPath}: {reason}");
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Phase times: read in {ReadTime.TotalSeconds:F1} s"));
    }

    private static GameAssetTables ReadAssets(PackageCache packages, AssetRegistry registry, ScriptLayouts layouts, LootDefinitionData loot,
        IReadOnlyList<MapContribution> maps, IReadOnlyDictionary<string, string> scenarios)
    {
        ItemSources sources = new(packages, registry, layouts);
        MapRuleSources rules = new(packages, layouts);
        LightningStormReader conditions = new(rules, sources);
        ItemTables items = ItemExtractor.Extract(packages, registry, layouts);
        ArchetypeClass[] arcs = [.. Arcs.All.Select(arc => arc.Class)];
        ImmutableArray<ArcDamageModel> arcDamage = Table(GameTables.ArcDamageModels, () => new ArcDamageModelReader(sources).Read(arcs));
        Dictionary<string, ArcDamageModel> damageByArc = arcDamage.ToDictionary(model => model.ArcClass, StringComparer.Ordinal);
        return new GameAssetTables(
            items,
            arcDamage,
            Table(GameTables.ArcWeapons, () => new ArcWeaponReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.ArcExplosions, () => new ArcExplosionReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.ArcFlames, () => new ArcFlameReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.ArcLasers, () => new ArcLaserReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.ArcRams, () => new ArcRamReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.ArcJumps, () => new ArcJumpReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.ArcShrapnel, () => new ArcShrapnelReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.ArcHazards, () => new ArcHazardReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.ArcWalkers, () => new ArcWalkerReader(sources).Read(arcs, damageByArc)),
            Table(GameTables.EnemyTables, () => EnemyTableReader.Read(sources)),
            Table(GameTables.ArcSpawnCosts, () => ArcSpawnCostReader.Read(new ArcBlueprints(sources), arcs)),
            CosmeticReader.Read(sources),
            EmoteReader.Read(sources, PlayerClasses.Pawn.Class),
            PlayerHealthReader.Read(sources, PlayerClasses.Pawn.Class),
            PlayerDownedReader.Read(sources, PlayerClasses.Pawn.Class, items.ItemsDestroyedWithOwner),
            ExperienceReader.Read(registry),
            new CharacterSkillReader(sources).Read(),
            Table(GameTables.Carryables, () => new CarryableReader(sources).Read()),
            Table(GameTables.CrashedArcs, () => new CrashedArcReader(rules).Read()),
            Table(GameTables.LandedProbes, () => new LandedProbeReader(rules).Read()),
            Table(GameTables.PingInfos, () => new PingInfoReader(sources).Read()),
            Table(GameTables.QuestTargets, () => QuestTargetReader.Targets(registry)),
            Table(GameTables.QuestEnemies, () => QuestTargetReader.Enemies(sources, arcs)),
            Table(GameTables.QuestClasses, () => new QuestClassReader(sources, rules).Read()),
            RaidMapReader.Read(sources, [.. maps.Select(map => map.World).Where(GameNames.Maps.All.Contains)], scenarios),
            [.. RoundConfigurationAssets.MapConditions.Select(conditions.Read)],
            ZiplineDefaultsReader.Read(rules),
            InteractionAnimationReader.Read(packages, layouts, loot.ContainerClasses.Select(row => row.SearchAnimation).OfType<string>(),
                maps.SelectMany(map => map.ExtractionAnimations)),
            DeathAnimationReader.Read(packages, layouts));
    }

    /// <summary>Reads the rows of a table; an error in the game's data names the table it was read for.</summary>
    /// <param name="table">The table's file name.</param>
    /// <param name="read">Reads its rows.</param>
    /// <typeparam name="T">The rows.</typeparam>
    /// <returns>The rows.</returns>
    /// <exception cref="InvalidDataException">The data the table is read from is malformed, or no longer has a member the table needs.</exception>
    internal static T Table<T>(string table, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException($"{table}: {error.Message}", error);
        }
    }

    private void WriteMovement(GameDataWriter writer)
    {
        GameDataJsonContext json = GameDataJsonContext.Default;
        writer.WriteTable(GameTables.DodgeRolls, Movement.DodgeRolls, json.DodgeRollSequence);
        writer.WriteTable(GameTables.VaultDefinitions, Movement.VaultDefinitions, json.VaultDefinitionSet);
        writer.WriteTable(GameTables.HeavyLandingLevels, Movement.HeavyLanding.Heavy, json.HeavyLandingLevel);
        writer.WriteTable(GameTables.RecoveryLandingLevels, Movement.HeavyLanding.Recovery, json.HeavyLandingLevel);
        writer.WriteTable(GameTables.KnockbackLevels, Movement.Knockbacks, json.KnockbackLevel);
        writer.WriteTable(GameTables.Ram, [Movement.Ram], json.RamSequence);
        writer.WriteTable(GameTables.GraphStateTags, Movement.GraphStateTags, json.String);
        writer.WriteTable(GameTables.CharacterGraph, Movement.CharacterGraph, json.String);
        writer.WriteTable(GameTables.SnapHookItem, [Movement.SnapHook], json.SnapHookItemDefaults);
        writer.WriteTable(GameTables.SprintBurstCurve, Movement.SprintBurstCurve, json.WeightedCurveKey);
    }

    private static void WriteItems(GameDataWriter writer, ItemTables items)
    {
        GameDataJsonContext json = GameDataJsonContext.Default;
        writer.WriteTable(GameTables.UsableItems, items.UsableItems, json.ItemDefinition);
        writer.WriteTable(GameTables.ItemValues, items.ItemValues, json.ItemValue);
        writer.WriteTable(GameTables.ItemDisplayTags, items.ItemDisplayTags, json.ItemDisplayTags);
        writer.WriteTable(GameTables.ItemDisplayNames, items.ItemDisplayNames, json.ItemDisplayName);
        writer.WriteTable(GameTables.WorldItemList, items.WorldItemList, json.String);
        writer.WriteTable(GameTables.Augments, items.Augments, json.AugmentDefinition);
        writer.WriteTable(GameTables.LoadoutFrames, items.LoadoutFrames, json.LoadoutFrameDefinition);
        writer.WriteTable(GameTables.Firearms, items.Firearms, json.FirearmDefinition);
        writer.WriteTable(GameTables.WeaponMods, items.WeaponMods, json.WeaponModDefinition);
        writer.WriteTable(GameTables.SpreadSettings, [items.SpreadSettings], json.SpreadSettings);
        writer.WriteTable(GameTables.AmmoTypes, items.AmmoTypes, json.String);
        writer.WriteTable(GameTables.Shields, items.Shields, json.ShieldDefinition);
        writer.WriteTable(GameTables.HealingItems, items.HealingItems, json.HealingItemDefinition);
        writer.WriteTable(GameTables.GadgetItems, items.GadgetItems, json.GadgetItemDefinition);
        writer.WriteTable(GameTables.Cameras, items.Cameras, json.CameraItemDefinition);
        writer.WriteTable(GameTables.JumpMines, items.JumpMines, json.JumpMineDefinition);
        writer.WriteTable(GameTables.Barricades, items.Barricades, json.BarricadeDefinition);
        writer.WriteTable(GameTables.DeployableZiplines, items.DeployableZiplines, json.DeployableZiplineDefinition);
        writer.WriteTable(GameTables.DeployableTraps, items.DeployableTraps, json.DeployableTrapDefinition);
        writer.WriteTable(GameTables.DoorBlockers, items.DoorBlockers, json.DoorBlockerDefinition);
        writer.WriteTable(GameTables.Throwables, items.Throwables, json.ThrowableDefinition);
        writer.WriteTable(GameTables.GroundFires, items.GroundFires, json.GroundFireDefinition);
        writer.WriteTable(GameTables.HealthSprays, items.HealthSprays, json.HealthSprayDefinition);
        writer.WriteTable(GameTables.FlameSprays, items.FlameSprays, json.FlameSprayDefinition);
        writer.WriteTable(GameTables.EmperorBeacons, items.EmperorBeacons, json.EmperorBeaconDefinition);
        writer.WriteTable(GameTables.BuriedLoot, [items.BuriedLoot], json.BuriedLoot);
        writer.WriteTable(GameTables.MeleeAttacks, items.MeleeAttacks, json.MeleeAttackDefinition);
        writer.WriteTable(GameTables.PickupBodies, items.PickupBodies, json.PickupBody);
        writer.WriteTable(GameTables.ItemPingInfos, items.PingInfos, json.ItemPingInfo);
        writer.WriteTable(GameTables.QuestItemGroups, items.QuestGroups, json.QuestItemGroups);
        writer.WriteTable(GameTables.MenuAugments, items.Menu.Augments, json.MenuItem);
        writer.WriteTable(GameTables.MenuCurrency, items.Menu.Currency, json.MenuItem);
        writer.WriteTable(GameTables.MenuGadgets, items.Menu.Gadgets, json.MenuItem);
        writer.WriteTable(GameTables.MenuSalvage, items.Menu.Salvage, json.MenuItem);
        writer.WriteTable(GameTables.MenuShields, items.Menu.Shields, json.MenuItem);
        writer.WriteTable(GameTables.MenuWeapons, items.Menu.Weapons, json.MenuItem);
        writer.WriteTable(GameTables.ItemSkins, [items.Skins], json.ItemSkinTable);
    }

    /// <summary>The tables that need the game's whole item catalogue and its gameplay assets.</summary>
    private sealed record GameAssetTables(
        ItemTables Items,
        ImmutableArray<ArcDamageModel> ArcDamage,
        ArcWeaponData ArcWeapons,
        ArcExplosionData ArcExplosions,
        ArcFlameData ArcFlames,
        ArcLaserData ArcLasers,
        ArcRamData ArcRams,
        ArcJumpData ArcJumps,
        ArcShrapnelData ArcShrapnel,
        ArcHazardData ArcHazards,
        ImmutableArray<ArcWalker> ArcWalkers,
        ImmutableArray<EnemyTable> EnemyTables,
        ImmutableArray<ArcSpawnCost> ArcSpawnCosts,
        ImmutableArray<CosmeticItem> Cosmetics,
        EmoteTable Emotes,
        PlayerHealthDefinition PlayerHealth,
        PlayerDownedDefinition PlayerDowned,
        ExperienceAssets Experience,
        ImmutableArray<CharacterSkillDefinition> Skills,
        ImmutableArray<CarryableDefinition> Carryables,
        ImmutableArray<CrashedArc> CrashedArcs,
        ImmutableArray<LandedProbe> LandedProbes,
        ImmutableArray<PingInfo> PingInfos,
        ImmutableArray<QuestTarget> QuestTargets,
        ImmutableArray<QuestEnemy> QuestEnemies,
        ImmutableArray<QuestClass> QuestClasses,
        ImmutableArray<RaidMap> RaidMaps,
        ImmutableArray<RoundConfiguration> MapConditions,
        ZiplineLineDefaults ZiplineDefaults,
        InteractionAnimationData Animations,
        DeathAnimationTable DeathAnimations);
}

/// <summary>What a map brings to the global tables.</summary>
/// <param name="World">The map's world name, which gets a row in the raid maps.</param>
/// <param name="ContainerClasses">The container Blueprint classes its packages name.</param>
/// <param name="ExtractionAnimations">The animation containers of its extraction points.</param>
internal sealed record MapContribution(string World, IReadOnlyList<string> ContainerClasses, IReadOnlyList<string> ExtractionAnimations);
