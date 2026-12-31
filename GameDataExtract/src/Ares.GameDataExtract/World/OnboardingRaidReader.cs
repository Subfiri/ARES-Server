using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads what only the onboarding raid has (<see cref="OnboardingRaid"/>) from the levels the map gets copies of and from its
/// game mode.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="components">Resolves the placed actors' world transforms and boxes.</param>
internal sealed class OnboardingRaidReader(MapRuleSources sources, ComponentReader components)
{
    private static readonly PackageObjectIndex s_checkpoint = PackageObjectIndex.FromScriptPath(OnboardingClasses.Checkpoint);
    private static readonly PackageObjectIndex s_box = PackageObjectIndex.FromScriptPath(BoxComponentMembers.ClassPath);

    private static readonly string s_elevator = ExtractionClasses.Of(ExtractionPointKind.OnboardingElevator).Package;

    private static readonly string[] s_blueprints =
        [OnboardingClasses.AmbushDoor, OnboardingClasses.Spawner, RooftopRaiderClasses.Package, PlacedPickupClasses.Blueprint, s_elevator];

    private readonly List<OnboardingCheckpoint> _checkpoints = [];
    private readonly List<AmbushDoor> _doors = [];
    private readonly List<OnboardingSpawner> _spawners = [];
    private readonly List<RooftopRaider> _raiders = [];
    private readonly List<PlacedPickup> _pickups = [];

    /// <summary>What the levels in <paramref name="cells"/> and the game mode class <paramref name="gameModeClass"/> hold.</summary>
    /// <exception cref="InvalidDataException">Something does not decode as expected, or the levels place not exactly one door of the ambush or raider on the roof.</exception>
    public OnboardingRaid Read(IEnumerable<MapCell> cells, string gameModeClass)
    {
        foreach (CookedPackage package in cells.Select(cell => sources.Load(cell.PackageName)))
        {
            foreach (ZenExport actor in PlacedActors.Actors(package))
            {
                try
                {
                    ReadActor(new ExportRef(package, actor));
                }
                catch (InvalidDataException error)
                {
                    throw new InvalidDataException($"{package.Header.ExportPath(actor.Index)}: {error.Message}", error);
                }
            }
        }

        if (_doors is not [{ } door] || _raiders is not [{ } raider])
        {
            throw new InvalidDataException($"The onboarding raid places {_doors.Count} doors for its ambush and {_raiders.Count} raiders on roofs");
        }

        ExportRef gameMode = MapGameModeReader.ClassDefault(sources, gameModeClass);
        return new OnboardingRaid(
            StartingItems(gameMode),
            new OnboardingLook(Parts(gameMode, OnboardingClasses.SkinParts), Parts(gameMode, OnboardingClasses.BackpackFrameParts),
                Parts(gameMode, OnboardingClasses.BackpackContainerParts)),
            OnboardingClasses.RespawnSeconds,
            [.. _checkpoints.OrderBy(checkpoint => checkpoint.Actor, StringComparer.Ordinal)],
            door,
            [.. _spawners.OrderBy(spawner => spawner.Actor, StringComparer.Ordinal)],
            raider,
            [.. _pickups.OrderBy(pickup => pickup.Actor, StringComparer.Ordinal)]);
    }

    private void ReadActor(ExportRef actor)
    {
        if (actor.Export.Class == s_checkpoint)
        {
            _checkpoints.Add(Checkpoint(actor));
            return;
        }

        switch (s_blueprints.FirstOrDefault(blueprint => PoweredActors.Is(actor.Package, actor.Export.Class, [blueprint])))
        {
            case OnboardingClasses.AmbushDoor:
                _doors.Add(Door(actor));
                break;
            case OnboardingClasses.Spawner:
                _spawners.Add(Spawner(actor));
                break;
            case RooftopRaiderClasses.Package:
                _raiders.Add(Raider(actor));
                break;
            case PlacedPickupClasses.Blueprint:
                _pickups.Add(Pickup(actor));
                break;
            case { } elevator when elevator == s_elevator:
                _spawners.Add(Elevator(actor));
                break;
        }
    }

    private OnboardingCheckpoint Checkpoint(ExportRef actor)
    {
        ExportRef respawn = Referred(actor.Package, sources.Members(actor, OnboardingClasses.RespawnPoint), OnboardingClasses.RespawnPoint);
        (Vector3D location, Rotator rotation) = Place(respawn, OnboardingClasses.RespawnRoot);
        return new OnboardingCheckpoint(
            actor.Export.Name,
            TriggerBoxReader.Read(components, actor.Package, Component(actor, OnboardingClasses.CheckpointBox).Export),
            sources.Flags(actor, [OnboardingClasses.FirstTimeOnly]).GetValueOrDefault(OnboardingClasses.FirstTimeOnly, true),
            location,
            rotation);
    }

    private AmbushDoor Door(ExportRef actor)
    {
        ExportRef breach = Component(actor, DoorClasses.BreachInteractionComponent);
        ExportRef blocker = Referred(actor.Package, sources.Own(actor, [OnboardingClasses.Blocker]), OnboardingClasses.Blocker);
        (Vector3D location, Rotator rotation) = Place(blocker, OnboardingClasses.BlockerRoot);
        BunkerInteraction interaction = BunkerInteractionReader.Read(sources, breach);
        PropertyBag own = sources.Members(breach, ExtractionMembers.HoldDuration, ExtractionMembers.AlignmentTime);
        return new AmbushDoor(
            actor.Package.Name,
            actor.Export.Name,
            interaction with
            {
                HoldSeconds = own.Contains(ExtractionMembers.HoldDuration) ? interaction.HoldSeconds : DoorClasses.BreachHoldSeconds,
                AlignmentSeconds = own.Contains(ExtractionMembers.AlignmentTime) ? interaction.AlignmentSeconds : DoorClasses.BreachAlignmentSeconds,
            },
            sources.Flags(breach, [ExtractorClasses.PersistHoldProgress]).GetValueOrDefault(ExtractorClasses.PersistHoldProgress),
            OnboardingClasses.AmbushSeconds,
            blocker.Export.Name,
            location,
            rotation,
            OnboardingClasses.BlockerRise);
    }

    private OnboardingSpawner Spawner(ExportRef actor)
    {
        Vector3D own = Place(actor, OnboardingClasses.SpawnerRoot).Location;
        Vector3D offset = sources.Members(actor, OnboardingClasses.SpawnLocation).Get(OnboardingClasses.SpawnLocation, default(Vector3D));
        return Arcs(actor, Boxes(actor), 0, new Vector3D(own.X + offset.X, own.Y + offset.Y, own.Z + offset.Z));
    }

    private OnboardingSpawner Elevator(ExportRef actor)
    {
        Vector3D own = PlacedRoot.Read(components.Scenes, ExtractionReader.Root(components.Scenes, actor)).Location;
        PropertyBag members = sources.Members(actor, OnboardingClasses.SpawnLocation, OnboardingClasses.SpawnDelay);
        Vector3D offset = members.Get(OnboardingClasses.SpawnLocation, default(Vector3D));
        return Arcs(actor, [], members.Get<double>(OnboardingClasses.SpawnDelay), new Vector3D(own.X - offset.X, own.Y - offset.Y, own.Z - offset.Z));
    }

    /// <summary>What the spawning component of <paramref name="actor"/> brings to <paramref name="location"/>.</summary>
    /// <exception cref="InvalidDataException">It brings several waves, or one that patrols no path.</exception>
    private OnboardingSpawner Arcs(ExportRef actor, ImmutableArray<TriggerBox> triggers, double delay, Vector3D location)
    {
        ExportRef component = Component(actor, OnboardingClasses.SpawnComponent);
        PropertyBag settings = sources.Members(component, HiddenBunkerClasses.WaveSettings).Get<PropertyBag>(HiddenBunkerClasses.WaveSettings);
        if (settings.Get(HiddenBunkerClasses.WaveCount, 1) != 1 || !settings.Get(OnboardingClasses.UsesPath, false))
        {
            throw new InvalidDataException($"{component.Path} does not bring one wave that patrols a path");
        }

        ExportRef sequence = sources.Asset(component, HiddenBunkerClasses.WaveSequence);
        ExportRef table = sources.Asset(sources.Export(sequence.Package.Name, $".Default__{sequence.Export.Name}"), HiddenBunkerClasses.WaveTable);
        return new OnboardingSpawner(
            actor.Export.Name,
            triggers,
            delay,
            DecimalRounding.Round(location, PlacedRoot.LocationDigits),
            table.Export.Name,
            new ReinforcementReader(sources).Table(table),
            Referred(actor.Package, settings, OnboardingClasses.Path).Export.Name);
    }

    private RooftopRaider Raider(ExportRef actor)
    {
        (Vector3D location, Rotator rotation) = Place(actor, RooftopRaiderClasses.Root);
        PropertyBag members = sources.Members(actor, RooftopRaiderClasses.HelpSeconds, RooftopRaiderClasses.DeathSeconds, RooftopRaiderClasses.WeaponDamage,
            RooftopRaiderClasses.Accuracy, RooftopRaiderClasses.MostHits);
        return new RooftopRaider(
            actor.Package.Name,
            actor.Export.Name,
            RooftopRaiderClasses.Blueprint,
            location,
            rotation,
            Boxes(actor),
            sources.Members(Component(actor, RooftopRaiderClasses.Health), RooftopRaiderClasses.MaxHealth).Get<double>(RooftopRaiderClasses.MaxHealth),
            sources.Asset(actor, RooftopRaiderClasses.Weapon).Path,
            members.Get(RooftopRaiderClasses.WeaponDamage, RooftopRaiderClasses.DefaultWeaponDamage),
            members.Get(RooftopRaiderClasses.Accuracy, RooftopRaiderClasses.DefaultAccuracy),
            members.Get(RooftopRaiderClasses.MostHits, RooftopRaiderClasses.DefaultMostHits),
            RooftopRaiderClasses.FirstShotSeconds,
            members.Get(RooftopRaiderClasses.HelpSeconds, RooftopRaiderClasses.DefaultHelpSeconds),
            members.Get(RooftopRaiderClasses.DeathSeconds, RooftopRaiderClasses.DefaultDeathSeconds),
            RooftopRaiderClasses.MuzzleHeight);
    }

    private PlacedPickup Pickup(ExportRef actor)
    {
        (Vector3D location, Rotator rotation) = Place(actor, PlacedPickupClasses.Root);
        PropertyBag own = sources.Own(actor, [PlacedPickupClasses.DataAsset, PlacedPickupClasses.Items]);
        return own.Get<object[]>(PlacedPickupClasses.Items, []) is [PropertyBag item]
            ? new PlacedPickup(actor.Package.Name, actor.Export.Name, location, rotation, Referred(actor.Package, own, PlacedPickupClasses.DataAsset).Path,
                item.Get<int>(OnboardingClasses.Amount))
            : throw new InvalidDataException("The pickup does not hold one item");
    }

    private ImmutableArray<StartingItem> StartingItems(ExportRef gameMode)
    {
        ExportRef list = sources.Asset(gameMode, OnboardingClasses.StartingItemList);
        return
        [
            .. sources.Own(list, [OnboardingClasses.ListItems]).Get<object[]>(OnboardingClasses.ListItems).Cast<PropertyBag>().Select(item => new StartingItem(
                Referred(list.Package, item, OnboardingClasses.ListItem).Path,
                item.Get<int>(OnboardingClasses.Amount),
                item.Get<double>(OnboardingClasses.Durability),
                item.Get(OnboardingClasses.Quality, 0))),
        ];
    }

    private ImmutableArray<string> Parts(ExportRef gameMode, string member) =>
        [.. sources.Members(gameMode, member).Get<object[]>(member).Cast<SoftObjectPath>().Select(part => part.Path)];

    private ImmutableArray<TriggerBox> Boxes(ExportRef actor) =>
    [
        .. actor.Package.Exports
            .Where(export => export.Class == s_box && export.Outer == PackageObjectIndex.FromExport(actor.Export.Index))
            .OrderBy(export => export.Name, StringComparer.Ordinal)
            .Select(export => TriggerBoxReader.Read(components, actor.Package, export)),
    ];

    private (Vector3D Location, Rotator Rotation) Place(ExportRef actor, string root) => PlacedRoot.Read(components.Scenes, Component(actor, root), tilted: true);

    private static ExportRef Component(ExportRef actor, string name) => PoweredActors.Component(actor.Package, actor.Export, name);

    private ExportRef Referred(CookedPackage package, PropertyBag values, string member) =>
        sources.Packages.Reference(package, values.Get<ObjectReference>(member).Value) ?? throw new InvalidDataException($"{package.Name}: {member} names nothing of the game's files");
}

/// <summary>Finds the enemy group table that the ARCs of another one call others in from.</summary>
/// <param name="sources">The packages and script layouts.</param>
internal sealed class ReinforcementReader(MapRuleSources sources)
{
    /// <summary>The name of that table for the ARCs of the enemy group table <paramref name="table"/>, or null when none of them calls others in.</summary>
    /// <exception cref="InvalidDataException">An ARC class does not decode, or they call others in from several tables.</exception>
    public string? Table(ExportRef table)
    {
        string[] found =
        [
            .. sources.Members(table, "GroupList").Get<object[]>("GroupList").Cast<PropertyBag>()
                .SelectMany(list => list.Get<object[]>("Groups", [])).Cast<PropertyBag>()
                .SelectMany(group => group.Get<object[]>("Kinds", [])).Cast<PropertyBag>()
                .Select(kind => kind.Get("EnemyType", SoftObjectPath.Null)).Where(type => !type.IsNull)
                .SelectMany(type => Called(sources.Export(type.PackageName, "." + type.AssetName))).Distinct(StringComparer.Ordinal),
        ];
        return found.Length < 2 ? found.FirstOrDefault() : throw new InvalidDataException($"The ARCs of {table.Path} call others in from {string.Join(", ", found)}");
    }

    private IEnumerable<string> Called(ExportRef enemyType)
    {
        SoftObjectPath arc = sources.Members(enemyType, ReinforcementMembers.EnemyClass).Get<SoftObjectPath>(ReinforcementMembers.EnemyClass);
        ExportRef service = sources.Export(arc.PackageName, $".Default__{arc.AssetName}:{ReinforcementMembers.CapabilityService}");
        if (sources.Nearest(service, ReinforcementMembers.Capabilities) is not ({ } values, { } package))
        {
            yield break;
        }

        foreach (PropertyBag capability in values.Get<object[]>(ReinforcementMembers.Capabilities, []).Cast<PropertyBag>())
        {
            if (sources.Packages.Reference(package, capability.Get(ReinforcementMembers.Ability, default(ObjectReference)).Value) is not { } ability)
            {
                continue;
            }

            ExportRef classDefault = sources.Export(ability.Package.Name, $".Default__{ability.Export.Name}");
            if (sources.Has(classDefault, ReinforcementMembers.EnemyTable))
            {
                yield return sources.Asset(classDefault, ReinforcementMembers.EnemyTable).Export.Name;
            }
        }
    }
}
