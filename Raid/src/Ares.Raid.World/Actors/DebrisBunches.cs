using Ares.Raid.World.Loot;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>A piece of debris as one player sees it.</summary>
/// <param name="Piece">The piece.</param>
/// <param name="ItemContainer">Id of what is inside among the player's containers while they have it open, else null.</param>
internal readonly record struct DebrisShown(DebrisView Piece, int? ItemContainer = null)
{
    /// <summary>What the player sees of the search.</summary>
    public LootView Search => Piece.Container.Search(Piece.Usable, ItemContainer);
}

/// <summary>
/// What clients are sent about the debris of the drops (<see cref="FallingDebris"/>). Each client moves a piece by itself from
/// when, where and how fast it starts, and puts it where the server says once it landed.
/// </summary>
/// <param name="replication">Replication context (knows the interaction enums).</param>
/// <param name="exports">What the pieces are spawned from.</param>
/// <param name="debris">The raid's debris.</param>
internal sealed class DebrisBunches(ReplicationContext replication, EmperorBeaconExports exports, FallingDebris debris) : ISpawnedActors<DebrisShown>
{
    // Dynamic ids, after those of the ARCs' projectiles. A piece's components take the ids after its own.
    private const ulong FirstGuid = 0x3E800000;
    private const ulong GuidStride = 8;
    private const ulong SearchOffset = 2;
    private const ulong ContainerOffset = 4;

    /// <summary>Id of the search interaction of a piece.</summary>
    /// <param name="piece">Piece index.</param>
    /// <returns>The id.</returns>
    public static ulong Interaction(int piece) => Guid(piece) + SearchOffset;

    /// <summary>The piece an interaction id belongs to.</summary>
    /// <param name="interaction">Interaction id.</param>
    /// <returns>Its index, or null when it is none of a piece that holds something.</returns>
    public int? Find(ulong interaction) =>
        interaction > FirstGuid && (interaction - FirstGuid) % GuidStride == SearchOffset && (interaction - FirstGuid) / GuidStride is var piece
        && piece < (ulong)debris.Count && debris[(int)piece].Debris.Container is not null ? (int)piece : null;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches() => exports.Bunches(exports.Debris);

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int actor, int channel, int sequence, DebrisShown state)
    {
        DebrisPiece piece = debris[actor];
        Dictionary<string, object?> values = state.Piece.Landed ? Landed(piece) : new Dictionary<string, object?>
        {
            [$"{PropertyNames.LandingData}.{PropertyNames.Start}"] = piece.Start,
            [$"{PropertyNames.LandingData}.{PropertyNames.Velocity}"] = piece.Velocity,
            [$"{PropertyNames.LandingData}.{PropertyNames.StartTime}"] = piece.StartsAt,
        };
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        values[PropertyNames.LootableDebris] = piece.Debris.Container is not null;
        return new SpawnedWorldActor(channel, Guid(actor), exports.Id(piece.Debris.ActorClass), [], [replication.Encode(ClassPaths.TransmitterDebris, values)])
        {
            Location = state.Piece.Landed ? piece.Location : piece.Start,
            Rotation = piece.Rotation,
        }.Open(sequence);
    }

    /// <inheritdoc />
    public ChannelBunch? ComponentExportBunch(int actor)
    {
        if (debris[actor].Debris.Container is not { } container)
        {
            return null;
        }

        StableSubobjectExport[] components =
        [
            new(Interaction(actor), Guid(actor), container.Interaction, 0),
            new(Guid(actor) + ContainerOffset, Guid(actor), container.Container, 0),
        ];
        return Bunches.Exports(new ObjectExports([new DynamicActorExport(Guid(actor)), .. components]), [.. components.Select(component => component.Guid)]);
    }

    /// <inheritdoc />
    public ChannelBunch ComponentBunch(int actor, int channel, DebrisShown state)
    {
        List<StableSubobjectContent> components = Components(actor, null, state);
        return Bunches.Actor(channel, writer => components.ForEach(component => component.Write(writer)));
    }

    /// <inheritdoc />
    /// <remarks>The client shows the impact when it is told of it apart from where the piece lies.</remarks>
    public ChannelBunch? UpdateBunch(int actor, int channel, DebrisShown shown, DebrisShown state)
    {
        bool lands = shown.Piece.Landed != state.Piece.Landed;
        ActorContentBlock? piece = lands ? replication.Encode(ClassPaths.TransmitterDebris, Landed(debris[actor])) : null;
        ActorContentBlock? impact = lands
            ? replication.Calls().Call(ClassPaths.TransmitterDebris, FunctionNames.MulticastSpawnImpactEffect,
                new Dictionary<string, object?> { [PropertyNames.Location] = debris[actor].Location }, RpcDirection.Multicast)
            : null;
        List<StableSubobjectContent> components = debris[actor].Debris.Container is null ? [] : Components(actor, shown.Search, state);
        return piece is null && components.Count == 0 ? null : Bunches.Actor(channel, writer =>
        {
            piece?.Write(writer);
            impact?.Write(writer);
            components.ForEach(component => component.Write(writer));
        });
    }

    private static ulong Guid(int piece) => FirstGuid + (GuidStride * (ulong)piece);

    private static Dictionary<string, object?> Landed(DebrisPiece piece) => new()
    {
        [PropertyNames.LandedLocation] = piece.Location,
        [PropertyNames.LandedRotation] = piece.Rotation,
    };

    // The search and the item container of a piece, as far as they differ from what a client shows.
    private List<StableSubobjectContent> Components(int piece, LootView? shown, DebrisShown state)
    {
        LootView now = state.Search;
        if (now == shown)
        {
            return [];
        }

        List<StableSubobjectContent> contents =
        [
            new(Interaction(piece), replication.Encode(LootContainerBlueprintMembers.InteractionClassPath, LootSearchValues.Interaction(now, shown, holdsEverySearch: false))),
        ];
        if (LootSearchValues.ItemContainer(now, shown) is { Count: > 0 } items)
        {
            contents.Add(new StableSubobjectContent(Guid(piece) + ContainerOffset, replication.Encode(LootContainerBlueprintMembers.ItemContainerClassPath, items)));
        }

        return contents;
    }
}
