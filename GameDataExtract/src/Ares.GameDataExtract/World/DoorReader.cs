using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Loot;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the regular doors placed in a map's persistent level and generated cells (<see cref="DoorPlacement"/>): actors
/// of a Blueprint made directly of the door script class (<see cref="DoorClasses.ActorClass"/>) or of the metro stations'
/// shutdown barriers (<see cref="DoorClasses.MetroBarrierClass"/>) or the Hidden Bunker's entrances
/// (<see cref="DoorClasses.BunkerDoorClass"/>) or the Harvesters' doors (<see cref="DoorClasses.HarvesterDoorClass"/>), each with both
/// <see cref="DoorClasses.InteractionComponents"/>. A puzzle's door (<see cref="DoorClasses.PuzzleBlueprints"/>,
/// <see cref="DoorClasses.PuzzleActorPrefix"/>) is one of them only when a device of the map's tables powers it. A door's
/// start flags (<see cref="DoorStartFlagMembers"/>) are the ones its header or its Blueprint defaults' headers list,
/// then the class defaults (<see cref="DoorStartFlagMembers.Defaults"/>); its unlock items
/// and exploit prevention area (<see cref="DoorUnlockMembers"/>) are those of the nearest object that lists them. Read
/// every level with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
internal sealed class DoorReader
{
    private const int MaxClassDepth = 32;
    private const string LevelPrefix = "PersistentLevel.";
    private const int PlaceDigits = 4;
    internal const int SecondsDigits = 4;

    private static readonly string[] s_flags = [.. DoorStartFlagMembers.Defaults.Select(flag => flag.Member)];

    private static readonly Dictionary<string, bool> s_defaults = DoorStartFlagMembers.Defaults.ToDictionary(flag => flag.Member, flag => flag.Default, StringComparer.Ordinal);

    private readonly MapRuleSources _sources;
    private readonly ComponentReader _components;
    private readonly DoorUnlockEventReader _unlockEvents;
    private readonly StormHutReader _huts;
    private readonly Dictionary<string, string?> _scriptClasses = new(StringComparer.Ordinal);
    private readonly List<DoorPlacement> _doors = [];
    private readonly HashSet<(string Cell, string Actor)> _puzzleDoors = [];

    /// <summary>A reader over <paramref name="sources"/> that resolves components with <paramref name="components"/>.</summary>
    /// <exception cref="InvalidDataException">The door script's interaction-state enum differs.</exception>
    public DoorReader(MapRuleSources sources, ComponentReader components)
    {
        _sources = sources;
        _components = components;
        _unlockEvents = new DoorUnlockEventReader(sources.Packages);
        _huts = new StormHutReader(sources);
        sources.CheckEnum(DoorClasses.InteractionState);
    }

    /// <summary>Reads the regular doors placed in the level <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A door lacks a button, or its start flags, unlock items, area, animation or the box that stops it do not decode.</exception>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package))
        {
            string? scriptClass = ScriptClass(package, actor.Class);
            bool barrier = scriptClass == DoorClasses.MetroBarrierClass;
            bool bunker = scriptClass == DoorClasses.BunkerDoorClass;
            bool holds = scriptClass == DoorClasses.HarvesterDoorClass;
            if (!(barrier || bunker || holds || scriptClass == DoorClasses.ActorClass))
            {
                continue;
            }

            if (IsPuzzleDoor(package, actor))
            {
                _puzzleDoors.Add((cell.PackageName, actor.Name));
            }

            string path = package.Header.ExportPath(actor.Index);
            if (DoorClasses.InteractionComponents.Any(component => package.Child(actor.Index, component) is null))
            {
                throw new InvalidDataException($"{path}: a regular door without both open/close buttons");
            }

            IReadOnlyDictionary<string, bool> flags;
            ImmutableArray<DoorUnlockItem> unlockItems;
            (string Cell, string Actor)? area;
            string? metro;
            BunkerEntrance? entrance;
            DoorButtonPlaces places;
            double? seconds;
            DoorStop? stopsClosing;
            HeldDoor? held;
            bool opensForGood;
            bool onlyFromInside;
            DoorBlockerPlaces? blockers;
            try
            {
                _huts.ReadDoor(package, actor);
                stopsClosing = package.Child(actor.Index, DoorClasses.StopClosingComponent) is { } trigger ? Stop(_components, package, trigger) : null;
                seconds = DoorPartReader.MoveSeconds(_sources, package, actor);
                places = ButtonPlaces(package, actor, holds);
                held = holds ? Held(package, actor) : null;
                metro = barrier ? MetroTag(new ExportRef(package, actor)) : null;
                entrance = bunker ? Entrance(new ExportRef(package, actor)) : null;
                flags = _sources.Flags(new ExportRef(package, actor), s_flags);
                unlockItems = UnlockItems(package, actor);
                area = ExploitPreventionArea(package, actor);
                blockers = Flag(flags, DoorStartFlagMembers.SealableWithDoorBlocker) ? BlockerPlaces(package, actor) : null;
                ExportRef? type = scriptClass == DoorClasses.ActorClass ? _sources.Packages.Resolve(package, actor.Class) : null;
                opensForGood = type is { } locked && Flag(flags, DoorStartFlagMembers.StartAsLocked) && _unlockEvents.OpensForGood(locked);
                onlyFromInside = type is { } blueprint && _unlockEvents.OnlyFromInside(blueprint);
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{path}: {error.Message}", error);
            }

            _doors.Add(new DoorPlacement(cell.PackageName, actor.Name)
            {
                DataLayer = MapCells.DataLayer(cell),
                StartAsOpened = Flag(flags, DoorStartFlagMembers.StartAsOpened),
                StartAsLocked = Flag(flags, DoorStartFlagMembers.StartAsLocked),
                StartAsSealed = Flag(flags, DoorStartFlagMembers.StartAsSealed),
                StartAsPowered = Flag(flags, DoorStartFlagMembers.StartAsPowered),
                BreachOpensDoor = Flag(flags, DoorStartFlagMembers.BreachOpensDoor),
                UnlockItems = unlockItems,
                ExploitPreventionArea = area?.Actor,
                ExploitPreventionAreaCell = area is { } other && other.Cell != cell.PackageName ? other.Cell : null,
                MetroTag = metro,
                Bunker = entrance,
                ButtonPlaces = places,
                OpeningSeconds = seconds is { } known ? DecimalRounding.Round(known, SecondsDigits) : null,
                StopsClosing = stopsClosing,
                Held = held,
                OpensForGood = opensForGood,
                Class = _sources.Packages.Resolve(package, actor.Class)?.Path,
                OnlyFromInside = onlyFromInside,
                BlockerPlaces = blockers,
            });
        }
    }

    /// <summary>The doors, ordered by cell and actor name (ordinal).</summary>
    /// <param name="areas">The map's exploit prevention areas.</param>
    /// <param name="powered">The doors the devices of the map's tables power; the other doors of puzzles are left out, as nothing in the tables opens them.</param>
    /// <exception cref="InvalidDataException">A door names an area the map does not place, or a Storm Hut is not where a shelter is.</exception>
    public ImmutableArray<DoorPlacement> Build(ImmutableArray<ExploitPreventionAreaPlacement> areas, IEnumerable<PoweredDoor> powered)
    {
        HashSet<(string, string)> unpowered = [.. _puzzleDoors.Except(powered.Select(door => (door.Cell, door.Actor)))];
        DoorPlacement[] doors = [.. _huts.AddTo([.. _doors.Where(door => !unpowered.Contains((door.Cell, door.Actor)))])];
        HashSet<(string, string)> known = [.. areas.Select(area => (area.Cell, area.Actor))];
        foreach (DoorPlacement door in doors)
        {
            if (door.ExploitPreventionArea is { } area && !known.Contains((door.ExploitPreventionAreaCell ?? door.Cell, area)))
            {
                throw new InvalidDataException($"{door.Cell}: door {door.Actor} names the exploit prevention area {area} of {door.ExploitPreventionAreaCell ?? door.Cell}, which the map does not place");
            }
        }

        return [.. doors.OrderBy(door => door.Cell, StringComparer.Ordinal).ThenBy(door => door.Actor, StringComparer.Ordinal)];
    }

    private bool IsPuzzleDoor(CookedPackage package, ZenExport actor) =>
        actor.Name.StartsWith(DoorClasses.PuzzleActorPrefix, StringComparison.Ordinal)
        || (_sources.Packages.Resolve(package, actor.Class) is { } type && DoorClasses.PuzzleBlueprints.Contains(type.Path, StringComparer.Ordinal));

    /// <summary>Where the door's buttons are; one that is held open has no others than its two open/close buttons.</summary>
    /// <exception cref="InvalidDataException">The door lacks a button, or its place does not decode.</exception>
    private DoorButtonPlaces ButtonPlaces(CookedPackage package, ZenExport actor, bool holds)
    {
        DoorButtonPlaces places = new(Place(DoorClasses.ExteriorInteractionComponent), Place(DoorClasses.InteriorInteractionComponent));
        return holds ? places : places with { Breach = Place(DoorClasses.BreachInteractionComponent), Unlock = Place(DoorClasses.UnlockInteractionComponent) };

        Vector3D Place(string name)
        {
            ZenExport button = package.Child(actor.Index, name) ?? throw new InvalidDataException($"The door has no {name}");
            return DecimalRounding.Round(_components.Scenes.WorldTransform(package, button).Translation, PlaceDigits);
        }
    }

    /// <summary>Where a Door Blocker hangs on either side of the door.</summary>
    /// <exception cref="InvalidDataException">A place, or that of the door itself, does not decode.</exception>
    private DoorBlockerPlaces BlockerPlaces(CookedPackage package, ZenExport actor)
    {
        ZenExport root = package.Child(actor.Index, DoorClasses.ExteriorInteractionComponent) ?? throw new InvalidDataException("The door has no open/close button");
        while (_components.Scenes.AttachParent(package, root) is { Outer: { Kind: PackageObjectKind.Export } outer } parent && outer.ExportIndex == actor.Index)
        {
            root = parent;
        }

        Transform door = _components.Scenes.WorldTransform(package, root);
        ExportRef target = new(package, actor);
        return new DoorBlockerPlaces(Place(DoorStartFlagMembers.FirstBlockerPlace), Place(DoorStartFlagMembers.SecondBlockerPlace));

        DoorBlockerPlace Place(string member)
        {
            Transform own = _sources.Nearest(target, member) is { } stored ? TransformMath.Read(stored.Values.Get<PropertyBag>(member)) : new Transform(Quaternion.Identity, default, Vector3D.One);
            Transform world = TransformMath.Compose(own, door);
            return new DoorBlockerPlace(DecimalRounding.Round(world.Translation, PlaceDigits), DecimalRounding.Round(TransformMath.ToRotator(world.Rotation), PlaceDigits));
        }
    }

    /// <summary>The box <paramref name="trigger"/> that keeps a door from closing, and who touches it.</summary>
    /// <param name="components">What resolves components.</param>
    /// <param name="package">The door's package.</param>
    /// <param name="trigger">The box's component.</param>
    /// <exception cref="InvalidDataException">The box does not decode, or its collision profile is another one.</exception>
    public static DoorStop Stop(ComponentReader components, CookedPackage package, ZenExport trigger)
    {
        string? profile = components.Collision(package, trigger).ProfileName;
        return new DoorStop(TriggerBoxReader.Read(components, package, trigger), profile switch
        {
            DoorClasses.PlayersAndArcsProfile => true,
            DoorClasses.PlayersProfile => false,
            _ => throw new InvalidDataException($"The box that keeps the door from closing has the collision profile {profile}"),
        });
    }

    /// <summary>How the door is held open.</summary>
    /// <exception cref="InvalidDataException">A value does not decode.</exception>
    private HeldDoor Held(CookedPackage package, ZenExport actor)
    {
        double open = _sources.Members(new ExportRef(package, actor), HeldDoorMembers.OpenDuration).Get(HeldDoorMembers.OpenDuration, HeldDoorMembers.DefaultOpenSeconds);
        return new HeldDoor(Button(DoorClasses.InteractionComponents[0]), Button(DoorClasses.InteractionComponents[1]), open);

        DoorHold Button(string name)
        {
            PropertyBag settings = _sources.Members(PoweredActors.Component(package, actor, name), ExtractionMembers.HoldDuration, ExtractionMembers.AlignmentTime);
            return new DoorHold(Seconds(ExtractionMembers.AlignmentTime, InteractionMovementParameters.DoorButtonAlignmentSeconds), Seconds(ExtractionMembers.HoldDuration, HeldDoorMembers.DefaultHoldSeconds));

            double Seconds(string member, double unset) => settings.Contains(member) ? LootNumbers.Single(settings.Get<float>(member)) : unset;
        }
    }

    /// <summary>
    /// The door's unlock items, from the nearest object of its archetype chain that lists them. None when an entry has no
    /// item class: nobody can carry that, so the unlock button never works.
    /// </summary>
    /// <exception cref="InvalidDataException">An item's class is not in the game, or it asks for fewer than one.</exception>
    private ImmutableArray<DoorUnlockItem> UnlockItems(CookedPackage package, ZenExport actor)
    {
        if (_sources.Nearest(new ExportRef(package, actor), DoorUnlockMembers.UnlockRequiredItems) is not { } stored)
        {
            return [];
        }

        ImmutableArray<DoorUnlockItem>.Builder items = ImmutableArray.CreateBuilder<DoorUnlockItem>();
        foreach (PropertyBag item in stored.Values.Get<object[]>(DoorUnlockMembers.UnlockRequiredItems, []).Cast<PropertyBag>())
        {
            ObjectReference reference = item.Get(DoorUnlockMembers.RequiredItem, new ObjectReference(0));
            if (reference.Value == 0)
            {
                return [];
            }

            ExportRef type = _sources.Packages.Reference(stored.Package, reference.Value) ?? throw new InvalidDataException("An unlock item is not a Blueprint class");
            int amount = item.Get(DoorUnlockMembers.RequiredAmount, 0);
            items.Add(amount >= 1
                ? new DoorUnlockItem(type.Path, amount, item.Get(DoorUnlockMembers.ConsumeItemOnInteract, false))
                : throw new InvalidDataException($"An unlock item asks for {amount} items"));
        }

        return items.ToImmutable();
    }

    /// <summary>
    /// The level package and actor name of the door's exploit prevention area, from the nearest object of its archetype
    /// chain that sets it. A door may name an area of another level of the map.
    /// </summary>
    /// <exception cref="InvalidDataException">The reference names no actor of a level.</exception>
    private (string Cell, string Actor)? ExploitPreventionArea(CookedPackage package, ZenExport actor)
    {
        if (_sources.Nearest(new ExportRef(package, actor), DoorUnlockMembers.LockedRoomExploitPreventionArea) is not { } stored
            || stored.Values.Get(DoorUnlockMembers.LockedRoomExploitPreventionArea, SoftObjectPath.Null) is not { IsNull: false } area)
        {
            return null;
        }

        return area.SubPath.StartsWith(LevelPrefix, StringComparison.Ordinal) && area.SubPath.IndexOf('.', LevelPrefix.Length) < 0
            ? (area.PackageName, area.SubPath[LevelPrefix.Length..])
            : throw new InvalidDataException($"The exploit prevention area {area.Path} is not an actor of a level");
    }

    /// <summary>The state a door starts in.</summary>
    /// <param name="sources">What the level refers to.</param>
    /// <param name="door">The placed door.</param>
    /// <returns>The state.</returns>
    /// <exception cref="InvalidDataException">The door does not decode.</exception>
    public static DoorState StartState(MapRuleSources sources, ExportRef door)
    {
        IReadOnlyDictionary<string, bool> flags = sources.Flags(door, s_flags);
        return DoorState.Start(Flag(flags, DoorStartFlagMembers.StartAsOpened), Flag(flags, DoorStartFlagMembers.StartAsSealed), Flag(flags, DoorStartFlagMembers.StartAsLocked),
            Flag(flags, DoorStartFlagMembers.StartAsPowered));
    }

    private static bool Flag(IReadOnlyDictionary<string, bool> flags, string name) => flags.GetValueOrDefault(name, s_defaults[name]);

    /// <summary>The name a metro station finds its barrier <paramref name="door"/> by: its only actor tag.</summary>
    /// <exception cref="InvalidDataException">The door has no tag, or several.</exception>
    private string MetroTag(ExportRef door) =>
        _sources.Own(door, [ActorMembers.Tags]).Get<object[]>(ActorMembers.Tags, []) is [string tag]
            ? tag
            : throw new InvalidDataException("A metro shutdown barrier without a single tag");

    /// <summary>How the bunker door <paramref name="door"/> opens with the doors it opens, or null when it is not the main entrance.</summary>
    /// <exception cref="InvalidDataException">A door it opens is not in its level.</exception>
    private BunkerEntrance? Entrance(ExportRef door)
    {
        if (!_sources.Flags(door, [BunkerEntranceMembers.MainEntrance]).GetValueOrDefault(BunkerEntranceMembers.MainEntrance))
        {
            return null;
        }

        return new BunkerEntrance(LootNumbers.Single(_sources.Members(door, BunkerEntranceMembers.OpenDelay).Get(BunkerEntranceMembers.OpenDelay, 0f)),
        [
            .. _sources.Own(door, [BunkerEntranceMembers.SecondaryDoors]).Get<object[]>(BunkerEntranceMembers.SecondaryDoors, []).Cast<ObjectReference>()
                .Select(other => _sources.Packages.Reference(door.Package, other.Value) is { } secondary && secondary.Package.Name == door.Package.Name
                    ? secondary.Export.Name
                    : throw new InvalidDataException("A door that opens with the bunker's main entrance is not in its level")),
        ]);
    }

    /// <summary>The script class <paramref name="index"/> is a Blueprint of; none for anything else.</summary>
    private string? ScriptClass(CookedPackage package, PackageObjectIndex index)
    {
        if (_sources.Packages.Resolve(package, index) is not { } type)
        {
            return null;
        }

        if (_scriptClasses.TryGetValue(type.Path, out string? known))
        {
            return known;
        }

        string? scriptClass = FirstScriptClass(type);
        _scriptClasses[type.Path] = scriptClass;
        return scriptClass;
    }

    /// <summary>The path of the first class of <paramref name="blueprint"/>'s super chain that is not a Blueprint.</summary>
    private string? FirstScriptClass(ExportRef blueprint)
    {
        ExportRef current = blueprint;
        for (int depth = 0; depth < MaxClassDepth; depth++)
        {
            if (_sources.Packages.Resolve(current.Package, current.Export.Super) is not { } super)
            {
                return _sources.Packages.ScriptPath(current.Export.Super);
            }

            current = super;
        }

        throw new InvalidDataException($"{blueprint.Path}: the class chain is too long");
    }
}
