using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World;

/// <summary>
/// Static object exports of the raid's world: the player actors' class defaults, the map's persistent
/// level and its script actor, the game state and game mode, the data layers and global actors, the
/// playable area, the HUD, the attribute set classes, the effects healing items play when a use completes and the animation sequences of the
/// emotes, and the sounds of the extraction points' shutdown warnings. Map objects
/// are never loaded by the client from an export (it loads the map itself on Welcome).
/// </summary>
public sealed class WorldImports
{
    // A data asset is no class: its export carries no network checksum.
    private const uint AssetChecksum = 0;

    // The client does not check a map object named without a checksum, as those of MapPaths.
    private const uint MapObjectChecksum = 0;

    // Nor does it check a class named without one: that of the map conditions' classes is not known for certain.
    private const uint UncheckedChecksum = 0;

    private readonly List<StaticObjectExport> _records = [];
    private readonly Dictionary<string, ulong> _archetypes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _classes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _itemEffects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _animations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _sounds = new(StringComparer.Ordinal);
    private readonly List<(GlobalActor Actor, ulong Guid)> _globalActors = [];
    private readonly Dictionary<FrigatePose, ulong> _frigatePoses = [];

    /// <summary>Builds the exports.</summary>
    /// <param name="catalog">Replication schemas.</param>
    /// <param name="gameData">The game data: the map and the items a character can hold.</param>
    /// <param name="condition">The map condition of the raids, whose actors and character components are exported too; null for none.</param>
    /// <param name="flashFreezes">Whether the raids have flash freezes, which show on characters with a component of theirs.</param>
    public WorldImports(ReplicationCatalog catalog, RaidGameData gameData, RoundConfiguration? condition = null, bool flashFreezes = false)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(gameData);
        MapData map = gameData.Map;
        HeldItemClasses = gameData.Items.HeldItemClasses;
        ShieldItemClasses = gameData.Items.Shields.ToDictionary(shield => shield.Key, shield => shield.Value.ItemClass);
        uint package = catalog.Class(ClassPaths.Package).Checksum;
        foreach (ArchetypeClass player in (ArchetypeClass[])[PlayerClasses.PlayerController, PlayerClasses.PlayerState, OnboardingMap.Pawn(map)])
        {
            (string archetypePackage, string name) = Split(player.Archetype);
            _archetypes[player.Class] = Add(Add(0, archetypePackage, package), name, catalog.Class(player.Class).Checksum);
        }

        ulong level = Level(map.MapPackage);
        uint levelScript = catalog.ReferenceClasses[map.World.LevelScriptClass].ExportChecksum
            ?? throw new InvalidOperationException("The level script class has no export checksum");
        LevelScriptGuid = Add(level, map.World.LevelScriptActorName, levelScript, noLoad: true);

        ArchetypeClass gameState = map.GameMode.GameState;
        string gameMode = map.GameMode.GameModeClass;
        (string statePackage, string stateName) = Split(gameState.Archetype);
        _archetypes[gameState.Class] = Add(Add(0, statePackage, package), stateName, catalog.Class(gameState.Class).Checksum);
        (string modePackage, string modeName) = Split(gameMode);
        _classes[gameMode] = Add(Add(0, modePackage, package), modeName, catalog.ReferenceClasses.GetValueOrDefault(gameMode)?.ExportChecksum ?? catalog.Class(gameMode).Checksum);

        DataLayersGuid = map.World.WorldDataLayersActorName is { } dataLayers
            ? Add(level, dataLayers, catalog.Class(MapWorldClasses.WorldDataLayers).Checksum, noLoad: true)
            : 0;
        foreach (GlobalActor actor in RaidProtocol.GlobalActors)
        {
            _globalActors.Add((actor, Add(level, actor.Name, catalog.Class(actor.Class).Checksum, noLoad: true)));
        }

        // An area of the persistent level is there for every client from the start, whatever cells it has loaded.
        // The onboarding map has a single game mode, so its area names none.
        PlayableArea = map.PlayableAreas.Where(area => map.Onboarding is not null || area.Tags.Contains(RaidProtocol.GameModeTag)).OrderByDescending(area => area.Level == map.MapPackage).FirstOrDefault()
            ?? throw new InvalidOperationException($"{map.WorldName} has no playable area for {RaidProtocol.GameModeTag}");
        ulong areaLevel = PlayableArea.Level == map.MapPackage ? level
            : Level(PlayableArea.Level, LevelCopyNames.CopyOf(map, PlayableArea.Level) is { } copy ? LevelCopyNames.World(copy) : null);
        PlayableAreaGuid = Add(areaLevel, PlayableArea.Actor, MapObjectChecksum, noLoad: true);

        (string hudPackage, string hudName) = Split(PlayerClasses.Hud);
        _classes[PlayerClasses.Hud] = Add(Add(0, hudPackage, package), hudName, PlayerClasses.HudExportChecksum);

        // Attribute sets are created at runtime: their classes are imported, not an archetype.
        foreach (AttributeSetDefaults set in CharacterDefaults.AttributeSets)
        {
            (string setPackage, string setName) = Split(set.Class);
            ulong outer = _records.FirstOrDefault(record => record.OuterGuid == 0 && record.Path == setPackage)?.Guid ?? Add(0, setPackage, package);
            _classes[set.Class] = Add(outer, setName, catalog.Class(set.Class).Checksum);
        }

        (string memberPackage, string memberName) = Split(PlayerClasses.SquadMember);
        ulong memberOuter = _records.FirstOrDefault(record => record.OuterGuid == 0 && record.Path == memberPackage)?.Guid ?? Add(0, memberPackage, package);
        (string _, string squadName) = Split(PlayerClasses.Squad.Archetype);
        _archetypes[PlayerClasses.Squad.Class] = Add(memberOuter, squadName, catalog.Class(PlayerClasses.Squad.Class).Checksum);
        _classes[PlayerClasses.SquadMember] = Add(memberOuter, memberName, catalog.Class(PlayerClasses.SquadMember).Checksum);

        foreach (string itemClass in HeldItemClasses.Values.Concat(ShieldItemClasses.Values).Distinct(StringComparer.Ordinal))
        {
            (string itemPackage, string itemName) = Split(itemClass);
            uint checksum = catalog.ReferenceClasses[itemClass].ExportChecksum
                ?? throw new InvalidOperationException("Item class has no export checksum");
            _classes[itemClass] = Add(Add(0, itemPackage, package), itemName, checksum);
        }

        foreach (string effect in gameData.Items.HealingItems.Values.Select(item => item.FinishUseEffect).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            (string effectPackage, string effectName) = Split(effect);
            ulong outer = _records.FirstOrDefault(record => record.OuterGuid == 0 && record.Path == effectPackage)?.Guid ?? Add(0, effectPackage, package);
            _itemEffects[effect] = Add(outer, effectName, AssetChecksum);
        }

        AddAnimations(gameData.Emotes.Animations);

        foreach (string sound in map.Rounds.Select(round => round.ExtractionShutdownSound).Append(condition?.ExtractionShutdownSound).OfType<string>()
            .Distinct(StringComparer.Ordinal))
        {
            (string soundPackage, string soundName) = Split(sound);
            _sounds[sound] = Add(Add(0, soundPackage, package), soundName, AssetChecksum);
        }

        foreach (RoundActor actor in WorldState.KnownActors(condition))
        {
            (string actorPackage, string actorName) = Split(actor.Class);
            _archetypes[actor.Class] = Add(Add(0, actorPackage, package), $"Default__{actorName}", UncheckedChecksum);
        }

        // Components are created at runtime: their classes are imported, like the attribute sets'.
        RoundComponents = flashFreezes
            ? [.. WorldState.KnownComponents(condition).Union([ClassPaths.ColdSnapCharacterComponent], StringComparer.Ordinal)]
            : WorldState.KnownComponents(condition);
        foreach (string component in RoundComponents)
        {
            (string componentPackage, string componentName) = Split(component);
            ulong outer = _records.FirstOrDefault(record => record.OuterGuid == 0 && record.Path == componentPackage)?.Guid ?? Add(0, componentPackage, package);
            _classes[component] = Add(outer, componentName, UncheckedChecksum);
        }

        // A level loaded under another name keeps the name of its world.
        if (RoundFrigate.LevelOf(condition) is { } shipLevel && condition?.Frigate is { } frigate)
        {
            FrigateShip = Add(Level(RoundFrigate.LevelPackageOf(frigate, shipLevel, map.CellLevels), RoundFrigate.WorldOf(frigate)), frigate.Ship, MapObjectChecksum, noLoad: true);
            (string descentPackage, string descentName) = Split(frigate.Descent);
            FrigateDescent = Add(Add(0, descentPackage, package), $"Default__{descentName}", UncheckedChecksum);
            foreach (IGrouping<string, FrigatePose> cell in map.FrigatePoses.GroupBy(pose => pose.Cell, StringComparer.Ordinal))
            {
                ulong cellLevel = Level(cell.Key);
                foreach (FrigatePose pose in cell)
                {
                    _frigatePoses[pose] = Add(cellLevel, pose.Actor, MapObjectChecksum, noLoad: true);
                }
            }
        }

        AddAnimations(gameData.Emotes.OtherAnimations);
        Exports = new ObjectExports(_records);
        return;

        void AddAnimations(IEnumerable<string> animations)
        {
            foreach (string animation in animations)
            {
                (string animationPackage, string animationName) = Split(animation);
                ulong outer = _records.FirstOrDefault(record => record.OuterGuid == 0 && record.Path == animationPackage)?.Guid ?? Add(0, animationPackage, package);
                _animations[animation] = Add(outer, animationName, AssetChecksum);
            }
        }

        ulong Level(string levelPackage, string? worldName = null)
        {
            ulong world = Add(Add(0, levelPackage, package, noLoad: true), worldName ?? map.WorldName, catalog.Class(ClassPaths.World).Checksum, noLoad: true);
            return Add(world, map.World.PersistentLevelName, catalog.Class(ClassPaths.Level).Checksum, noLoad: true);
        }
    }

    /// <summary>
    /// The replication schemas with the healing, firearm, shield, mine and Grappling Hook item classes the schemas do not know,
    /// each known by its game data. A healing item class has the replicated members of <see cref="ItemUseProtocol.HealingItemReplicatedClass"/>
    /// and is exported with its checksum. A held firearm class (<see cref="FirearmNodes.ByScriptClass"/>) is known by its
    /// script class and, as no class between it and <see cref="ClassPaths.ItemBase"/> declares replicated members,
    /// exported with <see cref="ClassPaths.ItemBase"/>'s checksum. A shield item class is known as an item base (its armor value is written apart,
    /// <see cref="ArmorItemProperties"/>) and is exported with <see cref="ArmorItemProperties.ExportChecksum"/>. The class
    /// of the effects healing items play on completion is known by its native ancestor. The item class of a mine, a trap
    /// or an Emperor Beacon shares where that goes as well, and so is known as and exported with the checksum of <see cref="ClassPaths.DeployableItem"/>.
    /// The classes of the Grappling Hook, the metal detectors, the cameras and the throwables declare no replicated members either and are known as an item base.
    /// </summary>
    /// <param name="catalog">The replication schemas.</param>
    /// <param name="gameData">The game data: the healing items, the held firearms, the shields, the mines, the Emperor Beacons, the Grappling Hook, the metal detectors, the cameras and the throwables.</param>
    /// <returns>The schemas with the item classes of all of them.</returns>
    public static ReplicationCatalog WithItemClasses(ReplicationCatalog catalog, RaidGameData gameData)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(gameData);
        uint checksum = catalog.Class(ItemUseProtocol.HealingItemReplicatedClass).Checksum;
        IEnumerable<ReferenceClass> healing = Unknown(gameData.Items.HealingItems.Values.Select(item => item.ItemClass))
            .Select(path => new ReferenceClass(path, ItemUseProtocol.HealingItemReplicatedClass, checksum));
        IEnumerable<ReferenceClass> firearms = Unknown(gameData.Items.HeldItemClasses.Where(held => gameData.Items.Firearms.ContainsKey(held.Key))
                .Select(held => held.Value))
            .Select(path => new ReferenceClass(path, ClassPaths.FirearmItem, catalog.Class(ClassPaths.ItemBase).Checksum));
        IEnumerable<ReferenceClass> shields = Unknown(gameData.Items.Shields.Values.Select(shield => shield.ItemClass))
            .Select(path => new ReferenceClass(path, ClassPaths.ItemBase, ArmorItemProperties.ExportChecksum));
        IEnumerable<ReferenceClass> effects = Unknown([catalog.Property(ItemUseProtocol.ItemEffectParameter).TypePath
                ?? throw new InvalidOperationException("The item effect parameter names no class")])
            .Select(path => new ReferenceClass(path, ItemUseProtocol.EffectDataAssetNativeClass));
        IEnumerable<ReferenceClass> putDown = Unknown(gameData.Items.Mines.Values.Select(mine => mine.ItemClass).Concat(gameData.Items.Barricades.Values.Select(barricade => barricade.ItemClass)).Concat(gameData.Data.Items.EmperorBeacons.Select(beacon => beacon.ItemClass))
                .Concat(gameData.Data.Items.DeployableTraps.Select(trap => trap.ItemClass)))
            .Select(path => new ReferenceClass(path, ClassPaths.DeployableItem, catalog.Class(ClassPaths.DeployableItem).Checksum));
        IEnumerable<ReferenceClass> gadgets = Unknown(gameData.Items.Traits.All.Where(item => item.Detector is not null || item.Camera is not null || item.Throwable is not null || item.Descender is not null
                    || item.Spray is not null || item.Flame is not null || item.Zipline is not null || item.UsableIndex == gameData.Items.GrapplingHookIndex)
                .Select(item => item.HeldClass!))
            .Select(path => new ReferenceClass(path, ClassPaths.ItemBase, catalog.Class(ClassPaths.ItemBase).Checksum));
        IEnumerable<ReferenceClass> gadgetItems = Unknown(gameData.Items.HeldItemClasses.Where(held => gameData.Items.Gadgets.ContainsKey(held.Key))
                .Select(held => held.Value))
            .Select(path => new ReferenceClass(path, ClassPaths.ItemBase, catalog.Class(ClassPaths.ItemBase).Checksum));
        IEnumerable<ReferenceClass> doorBlockers = Unknown(gameData.Data.Items.DoorBlockers.Select(blocker => blocker.ItemClass))
            .Select(path => new ReferenceClass(path, ClassPaths.DoorBlockerItem, catalog.Class(ClassPaths.DoorBlockerItem).Checksum));
        return catalog.WithReferenceClasses([.. healing, .. firearms, .. shields, .. effects, .. putDown, .. gadgets, .. gadgetItems, .. doorBlockers]);

        IEnumerable<string> Unknown(IEnumerable<string> paths) => paths.Distinct(StringComparer.Ordinal)
            .Where(path => !catalog.Classes.ContainsKey(path) && !catalog.ReferenceClasses.ContainsKey(path));
    }

    /// <summary>
    /// The replication schemas with the map's level script class, and its game mode class where they lack it. A map's level script
    /// replicates nothing beyond <see cref="ClassPaths.PioneerLevelScript"/>, so it is exported with that class's checksum and written with
    /// its layout. A game mode replicates nothing at all, so every one has the checksum of <see cref="ClassPaths.PioneerGameModeBase"/>.
    /// </summary>
    /// <param name="catalog">The replication schemas.</param>
    /// <param name="map">The map.</param>
    /// <returns>The schemas with both classes.</returns>
    public static ReplicationCatalog WithMapClasses(ReplicationCatalog catalog, MapData map)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(map);
        string gameMode = map.GameMode.GameModeClass;
        return catalog.WithReferenceClasses(
        [
            new ReferenceClass(map.World.LevelScriptClass, ClassPaths.PioneerLevelScript, catalog.Class(ClassPaths.PioneerLevelScript).Checksum),
            .. catalog.Classes.ContainsKey(gameMode)
                ? (ReferenceClass[])[]
                : [new ReferenceClass(gameMode, ClassPaths.PioneerGameModeBase, catalog.Class(ClassPaths.PioneerGameModeBase).Checksum)],
        ]);
    }

    /// <summary>
    /// The replication schemas with the class of the emotes' animation sequences, which the schemas know only as the type
    /// of the emote animation members; it is known as an object.
    /// </summary>
    /// <param name="catalog">The replication schemas.</param>
    /// <returns>The schemas with the animation sequence class.</returns>
    public static ReplicationCatalog WithEmoteClasses(ReplicationCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        string sequence = AnimationSequenceClass(catalog);
        return catalog.Classes.ContainsKey(sequence) || catalog.ReferenceClasses.ContainsKey(sequence)
            ? catalog
            : catalog.WithReferenceClasses([new ReferenceClass(sequence, ClassPaths.Object)]);
    }

    /// <summary>
    /// The replication schemas with the class of the extraction points' data assets, which the schemas know only as the
    /// type of the member that names one (the raider hatches replicate it), and with the class of the sounds of their
    /// shutdown warnings, known the same way.
    /// </summary>
    /// <param name="catalog">The replication schemas.</param>
    /// <returns>The schemas with the extraction data asset and sound classes.</returns>
    public static ReplicationCatalog WithExtractionClasses(ReplicationCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ReferenceClass[] unknown = [.. new[] { HatchClasses.DataAssetClass, SoundClass(catalog) }
            .Where(path => !catalog.Classes.ContainsKey(path) && !catalog.ReferenceClasses.ContainsKey(path))
            .Select(path => new ReferenceClass(path, ClassPaths.Object))];
        return unknown.Length == 0 ? catalog : catalog.WithReferenceClasses(unknown);
    }

    /// <summary>
    /// The replication schemas with the class of static meshes, which the schemas know only as the type of the member that
    /// names one: a full drop box replicates the mesh of what is in it.
    /// </summary>
    /// <param name="catalog">The replication schemas.</param>
    /// <returns>The schemas with the mesh class.</returns>
    public static ReplicationCatalog WithMeshClass(ReplicationCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Classes.ContainsKey(CollisionObjectClasses.StaticMesh) || catalog.ReferenceClasses.ContainsKey(CollisionObjectClasses.StaticMesh)
            ? catalog
            : catalog.WithReferenceClasses([new ReferenceClass(CollisionObjectClasses.StaticMesh, ClassPaths.Object)]);
    }

    /// <summary>The class of the sounds an announcement names.</summary>
    /// <param name="catalog">The replication schemas.</param>
    /// <returns>The class path.</returns>
    public static string SoundClass(ReplicationCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Property($"{StructPaths.WorldActivityAnnouncement}.{PropertyNames.Audio}").TypePath
            ?? throw new InvalidOperationException("The announcement names no sound class");
    }

    /// <summary>The class of the animation sequences an emote's animation data names.</summary>
    /// <param name="catalog">The replication schemas.</param>
    /// <returns>The class path.</returns>
    public static string AnimationSequenceClass(ReplicationCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Property($"{StructPaths.EmoteAnimationData}.{PropertyNames.AnimSequence}").TypePath
            ?? throw new InvalidOperationException("The emote animation names no sequence class");
    }

    /// <summary>All export records.</summary>
    public ObjectExports Exports { get; }

    /// <summary>Gameplay classes of the items a character can hold, by usable-item index.</summary>
    public IReadOnlyDictionary<ushort, string> HeldItemClasses { get; }

    /// <summary>Gameplay classes of the shields a character can equip, by usable-item index.</summary>
    public IReadOnlyDictionary<ushort, string> ShieldItemClasses { get; }

    /// <summary>The level script actor.</summary>
    public ulong LevelScriptGuid { get; }

    /// <summary>The world data layers actor; 0 on a map without data layers.</summary>
    public ulong DataLayersGuid { get; }

    /// <summary>The playable area (<see cref="ClassPaths.PlayableAreaLimiter"/>) of the raid's game mode.</summary>
    public PlayableAreaPlacement PlayableArea { get; }

    /// <summary>The id of <see cref="PlayableArea"/>.</summary>
    public ulong PlayableAreaGuid { get; }

    /// <summary>The Frigate in its level, which is apart from the map's; 0 without one.</summary>
    public ulong FrigateShip { get; }

    /// <summary>The actors that mark the places the Frigate can stay over; empty without one.</summary>
    public IReadOnlyDictionary<FrigatePose, ulong> FrigatePoses => _frigatePoses;

    /// <summary>The class default of the actor that flies the Frigate down; 0 without one.</summary>
    public ulong FrigateDescent { get; }

    /// <summary>Class-default (archetype) exports by class path.</summary>
    public IReadOnlyDictionary<string, ulong> Archetypes => _archetypes;

    /// <summary>Class exports by class path.</summary>
    public IReadOnlyDictionary<string, ulong> Classes => _classes;

    /// <summary>Class paths of the components the raids' map condition (<see cref="WorldState.KnownComponents"/>) or their flash freezes grant every character.</summary>
    public IReadOnlyList<string> RoundComponents { get; }

    /// <summary>Exports of the effect data assets healing items play when a use completes, by object path.</summary>
    public IReadOnlyDictionary<string, ulong> ItemEffects => _itemEffects;

    /// <summary>Exports of the animation sequences of every emote (<see cref="RaidEmotes.Animations"/> and <see cref="RaidEmotes.OtherAnimations"/>), by object path.</summary>
    public IReadOnlyDictionary<string, ulong> Animations => _animations;

    /// <summary>Exports of the sounds of the rounds' shutdown warnings, by object path.</summary>
    public IReadOnlyDictionary<string, ulong> Sounds => _sounds;

    /// <summary>Global actors of the persistent level with their ids.</summary>
    public IReadOnlyList<(GlobalActor Actor, ulong Guid)> GlobalActors => _globalActors;

    private static (string Outer, string Name) Split(string path)
    {
        int dot = path.LastIndexOf('.');
        return (path[..dot], path[(dot + 1)..]);
    }

    private ulong Add(ulong outer, string path, uint checksum, bool noLoad = false)
    {
        ulong guid = 3 + (2 * (ulong)_records.Count);
        _records.Add(new StaticObjectExport(guid, outer, path, checksum, noLoad));
        return guid;
    }
}
