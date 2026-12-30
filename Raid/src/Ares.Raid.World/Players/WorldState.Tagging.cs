using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The character's <c>TaggingComponent</c>: exports and client RPCs for Tracker Rounds marks.</summary>
public sealed partial class WorldState
{
    // Subobject name of the character's tagging component.
    private const string TaggingComponentName = "TaggingComponent";

    /// <summary>Exports naming the character's tagging component on its owning client.</summary>
    /// <param name="player">The shooter's world player.</param>
    /// <returns>The exports and the component id.</returns>
    public (ObjectExports Exports, ulong Root) TaggingExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return (new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(player.Tagging, player.Pawn, TaggingComponentName, Replication.Catalog.Class(ClassPaths.TaggingComponent).Checksum),
        ]), player.Tagging);
    }

    /// <summary>Sends <c>Client_AddTag</c> to the shooter's own client.</summary>
    /// <param name="player">The shooter's world player.</param>
    /// <param name="targetNetGuid">The marked target's network id.</param>
    /// <param name="actor">The target actor reference, or <c>0</c> if the shooter's client does not have it mapped.</param>
    /// <param name="offset">Hit offset from the target's actor location, in centimetres.</param>
    /// <param name="ttlSeconds">Duration of the mark in seconds.</param>
    /// <param name="location">The target's world location, in centimetres.</param>
    /// <returns>The tagging component's content block.</returns>
    public StableSubobjectContent AddTag(WorldPlayer player, ulong targetNetGuid, ulong actor, Vector3D offset, double ttlSeconds, Vector3D location)
    {
        ArgumentNullException.ThrowIfNull(player);
        RpcCodec calls = actor != 0
            ? Replication.Calls(new Dictionary<ulong, string> { [actor] = ClassPaths.Actor })
            : Replication.Calls();
        return new StableSubobjectContent(player.Tagging, calls.Call(
            ClassPaths.TaggingComponent,
            FunctionNames.ClientAddTag,
            new Dictionary<string, object?>
            {
                [PropertyNames.NetGuid] = targetNetGuid,
                [PropertyNames.Actor] = actor,
                [PropertyNames.Offset] = offset,
                [PropertyNames.Ttl] = ttlSeconds,
                [PropertyNames.InLocation] = location,
            },
            RpcDirection.Client));
    }

    /// <summary>Sends <c>Client_UpdateLocation</c> (unreliable) to the shooter's own client for an unmapped target.</summary>
    /// <param name="player">The shooter's world player.</param>
    /// <param name="targetNetGuid">The marked target's network id.</param>
    /// <param name="location">The target's current world location, in centimetres.</param>
    /// <returns>The tagging component's content block.</returns>
    public StableSubobjectContent UpdateTagLocation(WorldPlayer player, ulong targetNetGuid, Vector3D location)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.Tagging, Replication.Calls().Call(
            ClassPaths.TaggingComponent,
            FunctionNames.ClientUpdateLocation,
            new Dictionary<string, object?>
            {
                [PropertyNames.NetGuid] = targetNetGuid,
                [PropertyNames.Location] = location,
            },
            RpcDirection.Client));
    }
}
