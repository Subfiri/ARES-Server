using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The Storm Huts of one raid, shared by its connections: shelters with a locked door that takes a code. The shelter's own door
/// is in the same doorway and would still block it with the locked one open, so the raid goes without it. The game files don't
/// say how the game gets it out of the way.
/// </summary>
public sealed class StormHutStates
{
    private readonly DoorStates _doors;
    private readonly int[] _huts;

    private StormHutStates(DoorStates doors, int[] huts)
    {
        _doors = doors;
        _huts = huts;
    }

    /// <summary>Number of huts.</summary>
    public int Count => _huts.Length;

    /// <summary>The huts of a raid, whose shelters lose their own doors.</summary>
    /// <param name="placements">The map's doors, by index.</param>
    /// <param name="doors">The raid's doors.</param>
    /// <returns>The huts, or null in a raid without any.</returns>
    /// <exception cref="WorldPreparationException">A shelter's door is not a door of the map.</exception>
    public static StormHutStates? Of(IReadOnlyList<DoorPlacement> placements, DoorStates doors)
    {
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(doors);
        int[] huts = [.. StormHutCatalog.Huts(placements).Select(hut => hut.Door).Where(doors.Present)];
        if (huts.Length == 0)
        {
            return null;
        }

        Dictionary<(string Cell, string Actor), int> indexes = placements.Index().ToDictionary(door => (door.Item.Cell, door.Item.Actor), door => door.Index);
        foreach (StormHut hut in huts.Select(door => placements[door].Hut!))
        {
            doors.Remove(indexes.TryGetValue((hut.ShelterCell, hut.Shelter), out int shelter)
                ? shelter
                : throw new WorldPreparationException($"The map has no door {hut.Shelter}, which a Storm Hut replaces"));
        }

        return new StormHutStates(doors, huts);
    }

    /// <summary>Whether the alarm of a hut's lamp is on: from the moment someone unlocks the hut, for the rest of the raid.</summary>
    /// <param name="hut">Hut index.</param>
    /// <returns>True once it is.</returns>
    public bool Alarm(int hut) => !_doors.RoomLocked(_huts[hut]);
}

/// <summary>The lamps on the map's Storm Huts, by hut, as clients get them: on from the start, as their Blueprint has it, with the alarm on or off.</summary>
public sealed class StormHutCatalog : IPlacedDevices<bool>
{
    private readonly ReplicationContext _replication;
    private readonly ObjectExports _placed;
    private readonly FlashFreezeLamp[] _lamps;
    private readonly ulong[] _actors;

    private StormHutCatalog(ReplicationContext replication, MapPaths paths, FlashFreezeLamp[] lamps)
    {
        _replication = replication;
        _lamps = lamps;
        _actors = [.. lamps.Select(lamp => paths.MapObject(paths.Level(lamp.Cell), lamp.Actor))];
        _placed = paths.Exports();
    }

    /// <summary>The Storm Huts of a map.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <returns>How clients get their lamps, or null on a map without any.</returns>
    public static StormHutCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        FlashFreezeLamp[] lamps = [.. Huts(map.Doors).Select(hut => hut.Hut.Lamp)];
        return lamps.Length == 0 ? null : new StormHutCatalog(replication, paths, lamps);
    }

    /// <summary>Level that places a hut's lamp.</summary>
    /// <param name="hut">Hut index.</param>
    /// <returns>The level.</returns>
    public string Cell(int hut) => _lamps[hut].Cell;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => [Bunches.Exports(_placed, [_actors[device]])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, bool state) =>
        new StaticActorInitialization(new StaticActorReference(_actors[device]),
        [
            _replication.Encode(StormHutClasses.LampClass, new Dictionary<string, object?>
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
                [PropertyNames.IsOpen] = true,
                [PropertyNames.AlarmOn] = state,
            }),
        ]).ToBunch(channel, sequence);

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, bool previous, bool state) =>
        Bunches.Actor(channel, _replication.Encode(StormHutClasses.LampClass, new Dictionary<string, object?> { [PropertyNames.AlarmOn] = state }));

    // A map has all of its huts in one data layer, so the raid's huts are all of them or none.
    internal static IEnumerable<(int Door, StormHut Hut)> Huts(IReadOnlyList<DoorPlacement> doors) =>
        from door in doors.Index()
        where door.Item.Hut is not null
        select (door.Index, door.Item.Hut!);
}
