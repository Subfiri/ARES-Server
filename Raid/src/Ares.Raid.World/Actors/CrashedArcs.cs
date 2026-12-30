using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The wrecks of ARCs that spawners put on the map in one raid: Couriers, Probes, Rocketeers and Wasps. Their spawners work like
/// those of free-standing loot (<see cref="DynamicLootRuns"/>): the groups of the round pick which ones run, and each puts its
/// wrecks at some of its points. Raiders use them like the wrecks the maps place (<see cref="HuskStates"/>).
/// </summary>
public sealed class CrashedArcs
{
    // Salts of the random generators, so they differ from the raid's other draws of the same seed.
    private const int PickSalt = 0x43524153;
    private const int LootSalt = 0x57524543;
    private const int AlarmSalt = 0x43524C41;

    // Wrecks a spawner places when it does not say how many (RandomActorCount).
    private const int DefaultCount = 1;

    private readonly ImmutableArray<DynamicLootPlacement> _places;

    private CrashedArcs(ImmutableArray<DynamicLootPlacement> places, Husks wrecks, HuskStates states, ProbeAlarms alarms)
    {
        _places = places;
        States = states;
        Models = wrecks.Models;
        Alarms = alarms;
    }

    /// <summary>The crashed ARCs of a raid. The same seed gives the same ones.</summary>
    /// <param name="kinds">The kinds of crashed ARCs, by class.</param>
    /// <param name="map">The map's data.</param>
    /// <param name="round">The content query of the raid's round.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="fill">Draws what is in a container of a kind of wreck at a place.</param>
    /// <returns>The wrecks, or null in a raid without any.</returns>
    public static CrashedArcs? Of(IReadOnlyDictionary<string, CrashedArc> kinds, MapData map, GameplayTagQuery round, IReadOnlyCollection<string> activeDataLayers, int seed,
        Func<HuskModel, BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        Random random = new(seed ^ PickSalt);

        // None of the maps' spawners puts them in a volume, for which this would need the raid's collision, which is made with them in it.
        // Where a spawner draws a wreck that shocks whoever comes close, nothing lies: raids have no shock yet, and an ordinary wreck
        // there would be one the game does not have at that place.
        ImmutableArray<DynamicLootPlacement> places =
        [
            .. map.CrashedArcSpawners.Where(spawner => spawner.RunsAtStart).Concat(DynamicLootRuns.Pick(map.CrashedArcGroups, round, random)).Distinct()
                .Where(spawner => spawner.DataLayer is null || activeDataLayers.Contains(spawner.DataLayer))
                .SelectMany(spawner => DynamicLootRuns.Run(spawner, round, DefaultCount, null, random, out _))
                .Where(place => kinds.ContainsKey(place.Class) && !HuskClasses.IsStunning(place.Class)),
        ];
        Husks wrecks = Wrecks(places, type => kinds[type]);
        return HuskStates.Of(wrecks, activeDataLayers, seed ^ LootSalt, fill) is { } states
            ? new CrashedArcs(places, wrecks, states, new ProbeAlarms(states, places, type => kinds[type].Alarm, once: false, seed ^ AlarmSalt))
            : null;
    }

    /// <summary>Wrecks at some places as raiders use them.</summary>
    /// <param name="places">Where they stand or lie, and their classes.</param>
    /// <param name="kind">Finds the kind of a class.</param>
    /// <returns>The wrecks, in the order of the places.</returns>
    internal static Husks Wrecks(ImmutableArray<DynamicLootPlacement> places, Func<string, CrashedArc> kind)
    {
        CrashedArc[] models = [.. places.Select(place => place.Class).Distinct(StringComparer.Ordinal).Select(kind)];
        return new Husks([.. models.Select(model => model.Husk)], [.. places.Select(place => Wreck(place, Array.FindIndex(models, model => model.Husk.Class == place.Class)))]);

        Husk Wreck(DynamicLootPlacement place, int model) =>
            new("", null, place.Class, model, models[model].Breach is { } breach ? InWorld(place, breach) : null, [.. models[model].Searches.Select(search => InWorld(place, search))]);
    }

    /// <summary>What raiders did with them, by wreck index.</summary>
    public HuskStates States { get; }

    /// <summary>The noise of the Probes among them, and their calls for ARCs.</summary>
    public ProbeAlarms Alarms { get; }

    /// <summary>The kinds of wreck in the raid.</summary>
    public ImmutableArray<HuskModel> Models { get; }

    /// <summary>What they put in the way, from the raid's first tick to its end.</summary>
    public IEnumerable<Arrival> Arrivals => _places.Select(place => new Arrival(place.Class[..place.Class.LastIndexOf('.')], place.Location, place.Rotation, static () => true));

    /// <summary>Where a wreck lies, and its class.</summary>
    /// <param name="wreck">Wreck index.</param>
    /// <returns>The place.</returns>
    public DynamicLootPlacement Place(int wreck) => _places[wreck];

    /// <summary>Moves the wrecks on, with what raiders did to them.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        States.Advance(world);
        Alarms.Advance(world);
    }

    /// <summary>Whether a player at a place gets a wreck.</summary>
    /// <param name="wreck">Wreck index.</param>
    /// <param name="location">Where the player is.</param>
    /// <returns>True within <see cref="CrashedArcClasses.NetCullDistance"/> of it.</returns>
    public bool Relevant(int wreck, Vector3D location)
    {
        if (!double.IsFinite(location.X) || !double.IsFinite(location.Y) || !double.IsFinite(location.Z))
        {
            return false;
        }

        Vector3D place = _places[wreck].Location;
        double dx = place.X - location.X;
        double dy = place.Y - location.Y;
        double dz = place.Z - location.Z;
        double distSq = (dx * dx) + (dy * dy) + (dz * dz);
        return double.IsFinite(distSq) && distSq <= CrashedArcClasses.NetCullDistance * CrashedArcClasses.NetCullDistance;
    }

    // A place given relative to a wreck, in the world. A wreck may lie at a tilt; whoever uses it stands upright, turned as it is.
    private static HuskPlace InWorld(DynamicLootPlacement wreck, HuskPlace place)
    {
        Vector3D offset = wreck.Rotation.Rotate(place.Location);
        (double sin, double cos) = Math.SinCos(double.DegreesToRadians(place.Yaw));
        Vector3D heading = wreck.Rotation.Rotate(new Vector3D(cos, sin, 0));
        return new HuskPlace(new Vector3D(wreck.Location.X + offset.X, wreck.Location.Y + offset.Y, wreck.Location.Z + offset.Z), double.RadiansToDegrees(Math.Atan2(heading.Y, heading.X)));
    }
}
