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
/// Reads the devices of a map's Hidden Bunker (<see cref="HiddenBunker"/>): the actors that spawn its antennas, what the
/// antennas share, the relay they power and the consoles data is downloaded from. Read the persistent level and every cell with <see cref="ReadLevel"/>, then
/// <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="components">Reads scene components and their shapes.</param>
internal sealed class HiddenBunkerReader(MapRuleSources sources, ComponentReader components)
{
    private const string LevelPrefix = "PersistentLevel.";
    private const int Digits = 4;

    private static readonly PackageObjectIndex s_spawner = PackageObjectIndex.FromScriptPath(HiddenBunkerClasses.SpawnerClass);

    private static readonly Dictionary<string, BunkerDirection> s_directions =
        Enum.GetValues<BunkerDirection>().ToDictionary(direction => HiddenBunkerClasses.Antenna(direction).Class, StringComparer.Ordinal);

    private readonly List<BunkerAntennaSpot> _spots = [];
    private readonly BunkerDownloadReader _downloads = new(sources, components);
    private readonly HashSet<string?> _layers = [];
    private readonly Dictionary<string, (string Cell, ExportRef Relay)> _relays = new(StringComparer.Ordinal);

    /// <summary>Reads the spawners of antennas and the consoles placed in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A spawner or a console does not decode as expected.</exception>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => actor.Class == s_spawner))
        {
            ExportRef placed = new(package, actor);
            PropertyBag bag = sources.Own(placed, [HiddenBunkerClasses.Powers, HiddenBunkerClasses.SpawnedTypes]);
            if (Direction(placed, bag) is not { } direction)
            {
                continue;
            }

            foreach (ObjectReference powered in bag.Get<object[]>(HiddenBunkerClasses.Powers, []).Cast<ObjectReference>())
            {
                ExportRef relay = sources.Packages.Reference(package, powered.Value) ?? throw new InvalidDataException($"{placed.Path} powers a script object");
                _relays[$"{relay.Package.Name}:{relay.Export.Name}"] = (relay.Package.Name, relay);
            }

            ZenExport root = package.Child(actor.Index, HiddenBunkerClasses.SpawnerRoot) ?? throw new InvalidDataException($"{placed.Path} has no {HiddenBunkerClasses.SpawnerRoot}");
            (Vector3D location, Rotator rotation) = PlacedRoot.Read(components.Scenes, new ExportRef(package, root), tilted: true);
            _layers.Add(MapCells.DataLayer(cell));
            _spots.Add(new BunkerAntennaSpot(cell.PackageName, actor.Name, direction, location, rotation, InteractionPlace(direction)));
        }

        if (_downloads.ReadLevel(cell, package))
        {
            _layers.Add(MapCells.DataLayer(cell));
        }
    }

    /// <summary>The devices read so far, or null on a map without antennas.</summary>
    /// <exception cref="InvalidDataException">
    /// The antennas and consoles are not in one data layer, the antennas do not power one relay, there is none of a direction, or a Blueprint does not decode as expected.
    /// </exception>
    public HiddenBunker? Build()
    {
        if (_spots.Count == 0)
        {
            return null;
        }

        if (_layers.Count != 1 || _layers.Single() is not { } layer)
        {
            throw new InvalidDataException("The bunker's antennas and consoles are not all in one data layer");
        }

        if (_relays.Count != 1)
        {
            throw new InvalidDataException($"The bunker's antennas power {_relays.Count} relays");
        }

        BunkerDirection[] missing = [.. Enum.GetValues<BunkerDirection>().Except(_spots.Select(spot => spot.Direction))];
        if (missing.Length != 0)
        {
            throw new InvalidDataException($"The bunker has no antenna in the {string.Join(", ", missing)}");
        }

        AntennaValues[] antennas = [.. Enum.GetValues<BunkerDirection>().Select(Antenna).Distinct()];
        if (antennas.Length != 1)
        {
            throw new InvalidDataException("The bunker's antennas have different interactions or times");
        }

        (string cell, ExportRef relay) = _relays.Values.Single();
        return new HiddenBunker(layer, Relay(cell, relay), antennas[0].Request, antennas[0].RequestSeconds, antennas[0].Activation, antennas[0].Waves,
            [.. _spots.OrderBy(spot => spot.Cell, StringComparer.Ordinal).ThenBy(spot => spot.Actor, StringComparer.Ordinal)],
            _downloads.Build());
    }

    // The direction of the antenna a spawner places; null for a spawner of anything else.
    private BunkerDirection? Direction(ExportRef spawner, PropertyBag bag)
    {
        BunkerDirection?[] directions =
        [
            .. bag.Get<object[]>(HiddenBunkerClasses.SpawnedTypes, []).Cast<PropertyBag>()
                .Select(type => sources.Packages.Reference(spawner.Package, type.Get(HiddenBunkerClasses.SpawnedType, default(ObjectReference)).Value))
                .Select(type => type is { } known && s_directions.TryGetValue(known.Path, out BunkerDirection direction) ? direction : (BunkerDirection?)null),
        ];
        return directions.All(direction => direction is null) ? null
            : directions.Length == 1 ? directions[0]
            : throw new InvalidDataException($"{spawner.Path} spawns an antenna or something else");
    }

    private BunkerRelay Relay(string cell, ExportRef relay)
    {
        ZenExport component = relay.Package.Child(relay.Export.Index, HiddenBunkerClasses.RelayPower)
            ?? throw new InvalidDataException($"{relay.Path} has no {HiddenBunkerClasses.RelayPower}");
        PropertyBag power = sources.Members(new ExportRef(relay.Package, component), HiddenBunkerClasses.ActivationsRequired, HiddenBunkerClasses.RelayPowers);
        SoftObjectPath[] doors = [.. power.Get<object[]>(HiddenBunkerClasses.RelayPowers, []).Cast<SoftObjectPath>()];
        return doors is [var door] && door.SubPath.StartsWith(LevelPrefix, StringComparison.Ordinal)
            ? new BunkerRelay(cell, relay.Export.Name, power.Get(HiddenBunkerClasses.ActivationsRequired, HiddenBunkerClasses.DefaultActivationsRequired),
                door.PackageName, door.SubPath[LevelPrefix.Length..])
            : throw new InvalidDataException($"{relay.Path} powers {doors.Length} actors, not one door");
    }

    // Where the interactions of a direction's antenna are, relative to it: that of the request, which the activation's is at most a hand's width from.
    private Vector3D InteractionPlace(BunkerDirection direction)
    {
        ExportRef request = sources.Export(HiddenBunkerClasses.Package(direction), $".{TemplateName(direction)}:{HiddenBunkerClasses.RequestComponent}");
        return DecimalRounding.Round(components.Scenes.WorldTransform(request.Package, request.Export).Translation, Digits);
    }

    private static string TemplateName(BunkerDirection direction)
    {
        string archetype = HiddenBunkerClasses.Antenna(direction).Archetype;
        return archetype[(archetype.LastIndexOf('.') + 1)..];
    }

    private AntennaValues Antenna(BunkerDirection direction)
    {
        string name = TemplateName(direction);
        ExportRef antenna = sources.Export(HiddenBunkerClasses.Package(direction), "." + name);
        PropertyBag values = sources.Members(antenna, HiddenBunkerClasses.RequestSeconds, HiddenBunkerClasses.WaveLocation);
        if (!values.Contains(HiddenBunkerClasses.WaveLocation))
        {
            throw new InvalidDataException($"{antenna.Path} sets no {HiddenBunkerClasses.WaveLocation}");
        }

        return new AntennaValues(Interaction(HiddenBunkerClasses.RequestComponent), values.Get(HiddenBunkerClasses.RequestSeconds, HiddenBunkerClasses.DefaultRequestSeconds),
            Interaction(HiddenBunkerClasses.ActivationComponent), Waves(Component(HiddenBunkerClasses.WaveComponent), values.Get<Vector3D>(HiddenBunkerClasses.WaveLocation)));

        ExportRef Component(string component) => sources.Export(antenna.Package.Name, $".{name}:{component}");

        BunkerInteraction Interaction(string component) => BunkerInteractionReader.Read(sources, Component(component));
    }

    // The waves of an antenna: the direction's Blueprint sets their times, the one all four derive from the class that spawns them.
    private BunkerWaves Waves(ExportRef component, Vector3D location)
    {
        PropertyBag settings = sources.Members(component, HiddenBunkerClasses.WaveSettings).Get<PropertyBag>(HiddenBunkerClasses.WaveSettings);
        return new BunkerWaves(settings.Get<int>(HiddenBunkerClasses.WaveCount), settings.Get<double>(HiddenBunkerClasses.WaveDelay),
            BunkerEnemyTable.Name(sources, component, HiddenBunkerClasses.WaveSequence), location);
    }

    private sealed record AntennaValues(BunkerInteraction Request, double RequestSeconds, BunkerInteraction Activation, BunkerWaves Waves);
}

/// <summary>Reads which ARCs a device brings.</summary>
internal static class BunkerEnemyTable
{
    /// <summary>
    /// Name of the enemy group table of the class that member <paramref name="sequence"/> of the spawning component
    /// <paramref name="component"/> names.
    /// </summary>
    /// <exception cref="InvalidDataException">The component names no Blueprint class, or that class no table.</exception>
    public static string Name(MapRuleSources sources, ExportRef component, string sequence) => Of(sources, sources.Asset(component, sequence));

    /// <summary>Name of the enemy group table of Blueprint class <paramref name="type"/>, which spawns ARCs.</summary>
    /// <exception cref="InvalidDataException">The class names no table.</exception>
    public static string Of(MapRuleSources sources, ExportRef type) =>
        sources.Asset(sources.Export(type.Package.Name, $".Default__{type.Export.Name}"), HiddenBunkerClasses.WaveTable).Export.Name;
}

/// <summary>Reads an interaction template of a device of the Hidden Bunker over the standard interaction's class defaults.</summary>
internal static class BunkerInteractionReader
{
    /// <summary>The interaction of the component template <paramref name="template"/>.</summary>
    /// <param name="sources">The packages and script layouts.</param>
    /// <param name="template">The component template.</param>
    /// <param name="expected">
    /// The type a template of its class has when it sets none, if that is not the standard interaction's. Only such a class may go on
    /// until something ends it; nothing else ARES reads does.
    /// </param>
    /// <exception cref="InvalidDataException">The template does not decode as expected, or has a type its device can't have.</exception>
    public static BunkerInteraction Read(MapRuleSources sources, ExportRef template, StandardInteractionType expected = StandardInteractionDefaults.InteractionType)
    {
        PropertyBag settings = sources.Members(template, ExtractionMembers.InteractionType, ExtractionMembers.HoldDuration, ExtractionMembers.AlignmentTime);
        StandardInteractionType type = (StandardInteractionType)settings.Get(ExtractionMembers.InteractionType, (byte)expected);
        if (type != expected && type is not (StandardInteractionType.Press or StandardInteractionType.Hold))
        {
            throw new InvalidDataException($"{template.Path} is a {type} interaction");
        }

        double hold = type == StandardInteractionType.Continuous ? 0
            : settings.Contains(ExtractionMembers.HoldDuration) ? LootNumbers.Single(settings.Get<float>(ExtractionMembers.HoldDuration)) : StandardInteractionDefaults.HoldSeconds;
        double alignment = settings.Contains(ExtractionMembers.AlignmentTime)
            ? LootNumbers.Single(settings.Get<float>(ExtractionMembers.AlignmentTime))
            : InteractionMovementParameters.DefaultAlignmentSeconds;
        return new BunkerInteraction(type, hold, alignment, Container(sources, template));
    }

    // The reference is to an object of the package that stores it, which can be that of a parent Blueprint.
    private static string? Container(MapRuleSources sources, ExportRef template)
    {
        if (sources.Nearest(template, ExtractionMembers.AnimationContainer) is not { } nearest)
        {
            return null;
        }

        ObjectReference container = nearest.Values.Get(ExtractionMembers.AnimationContainer, default(ObjectReference));
        return container.IsNull
            ? null
            : (sources.Packages.Reference(nearest.Package, container.Value) ?? throw new InvalidDataException($"{template.Path}: the animation container is a script object")).Package.Name;
    }
}
