using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Onboarding;

/// <summary>What clients get of the raider on the roof over their own channel.</summary>
/// <param name="Shots">The shots they fired (<see cref="RoofRaider.Shots"/>): the client plays one whenever there are more.</param>
public readonly record struct RoofRaiderView(byte Shots);

/// <summary>
/// The raider on the roof as clients get them (<see cref="RoofRaider"/>). A level places them: they and their health component are
/// named by their path in it. Hits are told one by one: clients work out from them that the raider wakes up and that they are dead.
/// </summary>
public sealed class RoofRaiderCatalog : IPlacedDevices<RoofRaiderView>
{
    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;
    private readonly ulong _health;

    private RoofRaiderCatalog(ReplicationContext replication, MapPaths paths, RooftopRaider raider)
    {
        _replication = replication;
        Cell = raider.Cell;
        Actor = paths.MapObject(paths.Level(raider.Cell), raider.Actor);
        _health = paths.MapObject(Actor, RooftopRaiderClasses.Health);
        _exports = paths.Exports();
    }

    /// <summary>The level that places them.</summary>
    public string Cell { get; }

    /// <summary>Their network id.</summary>
    public ulong Actor { get; }

    /// <summary>The raider of a map.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <returns>The catalog, or null on a map without one.</returns>
    public static RoofRaiderCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return map.Onboarding is { Raider: { } raider } ? new RoofRaiderCatalog(replication, paths, raider) : null;
    }

    /// <inheritdoc />
    /// <remarks>The path is so long that each object has its own bunch.</remarks>
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => [Bunches.Exports(_exports, [Actor]), Bunches.Exports(_exports, [_health])];

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device, IReadOnlyDictionary<string, string> levels) =>
        [Bunches.Exports(_exports, [Actor], levels), Bunches.Exports(_exports, [_health], levels)];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, RoofRaiderView state)
    {
        ActorContentBlock content = Encode(new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.NumberOfShotsFired] = (ulong)state.Shots,
        });
        return new StaticActorInitialization(new StaticActorReference(Actor), [content]).ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, RoofRaiderView previous, RoofRaiderView state) =>
        Bunches.Actor(channel, Encode(new Dictionary<string, object?> { [PropertyNames.NumberOfShotsFired] = (ulong)state.Shots }));

    /// <summary>Tells a client of a hit on them.</summary>
    /// <param name="channel">The raider's channel.</param>
    /// <param name="hit">The hit.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch HitBunch(int channel, RoofRaiderHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        NetObjectReference shooter = new(hit.Shooter);
        DamageTakenCall call = new(shooter, shooter, (float)hit.Damage, (float)(hit.Before - hit.After), ArcDamageType.Blunt, (float)hit.After, (float)hit.Before,
            hit.From, hit.Impact, hit.Normal);
        return Bunches.Actor(channel, new StaticSubobjectContent(_health, ActorHealthComponentCalls.Block(call)).Write);
    }

    private ActorContentBlock Encode(Dictionary<string, object?> values) => _replication.Encode(ClassPaths.BpOnboardingRooftopRaiderC, values);
}
