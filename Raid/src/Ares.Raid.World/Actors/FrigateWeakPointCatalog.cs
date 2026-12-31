using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The weak points aboard the Frigate as clients get them (<see cref="FrigateWeakPoints"/>). The ship's level places them: each
/// is named by its path in it. A destroyed one keeps its channel, so that whoever comes later hides it too and sees its light at
/// the door out. What a panel shows comes with the round's own actor instead.
/// </summary>
public sealed class FrigateWeakPointCatalog : IPlacedDevices<FrigateWeakPointView>
{
    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;
    private readonly ulong[] _actors;

    private FrigateWeakPointCatalog(ReplicationContext replication, MapPaths paths, ulong level, IReadOnlyList<FrigateWeakPoint> points)
    {
        _replication = replication;
        _actors = [.. points.Select(point => paths.MapObject(level, point.Actor))];
        _exports = paths.Exports();
    }

    /// <summary>The weak points aboard the ship of a round.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <param name="round">The raid's map condition, or null for none.</param>
    /// <returns>The catalog, or null in a round without the ship and with game data that does not hold them.</returns>
    public static FrigateWeakPointCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map, RoundConfiguration? round)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return !map.FrigatePoses.IsEmpty && round is { Frigate.Devices: { WeakPoints: not null } devices } && RoundFrigate.LevelOf(round) is not null
            ? new FrigateWeakPointCatalog(replication, paths, RoundFrigate.LevelIn(paths, round, map.CellLevels), FrigateWeakPoints.InRaid(devices))
            : null;
    }

    /// <summary>Number of weak points.</summary>
    public int Count => _actors.Length;

    /// <summary>Network id of a weak point.</summary>
    /// <param name="point">Its index.</param>
    /// <returns>The id.</returns>
    public ulong Actor(int point) => _actors[point];

    /// <summary>The weak point a network id belongs to.</summary>
    /// <param name="actor">The id.</param>
    /// <returns>Its index, or null when it is none.</returns>
    public int? Find(ulong actor) => Array.IndexOf(_actors, actor) is >= 0 and var point ? point : null;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => [Bunches.Exports(_exports, [_actors[device]])];

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device, IReadOnlyDictionary<string, string> levels) => [Bunches.Exports(_exports, [_actors[device]], levels)];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, FrigateWeakPointView state)
    {
        Dictionary<string, object?> values = Changes(default, state);
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        return new StaticActorInitialization(new StaticActorReference(_actors[device]), [_replication.Encode(FrigateDeviceMembers.WeakPointClass, values)]).ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, FrigateWeakPointView previous, FrigateWeakPointView state) =>
        Bunches.Actor(channel, _replication.Encode(FrigateDeviceMembers.WeakPointClass, Changes(previous, state)));

    // What is not as a client has it. The ship's level has every weak point visible and whole.
    private static Dictionary<string, object?> Changes(FrigateWeakPointView shown, FrigateWeakPointView state)
    {
        (string Name, bool Shown, bool Now)[] members =
        [
            (PropertyNames.Hidden, shown.Hidden, state.Hidden),
            (PropertyNames.Activated, shown.Activated, state.Activated),
            (PropertyNames.Destroyed, shown.Destroyed, state.Destroyed),
        ];
        return members.Where(member => member.Now != member.Shown).ToDictionary(member => member.Name, object? (member) => member.Now);
    }
}
