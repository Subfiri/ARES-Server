using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests.World;

public sealed class TaggingRpcTests
{
    private const ulong TargetGuid = 42001;

    [Fact]
    public void WorldState_encodes_ClientAddTag_and_ClientUpdateLocation_on_TaggingComponent()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => 0, "Lighting.GreyMorning", () => 123456789);
        worlds.Prepare("match", [42]);
        WorldState state = worlds.Current!.State;
        WorldPlayer shooter = state.PlayerFor(new SessionPrincipal(42, "match"), new UniqueNetId(5, "42", "", false, false), default);

        Vector3D offset = new(1, 2, 50);
        Vector3D location = new(1000, 2000, 300);

        StableSubobjectContent add = state.AddTag(shooter, TargetGuid, actor: TargetGuid, offset, ttlSeconds: 5.0, location);
        Assert.Equal(shooter.Tagging, add.Guid);

        StableSubobjectContent update = state.UpdateTagLocation(shooter, TargetGuid, location);
        Assert.Equal(shooter.Tagging, update.Guid);

        RpcCodec codec = new(new ValueCodec(GameReplication.Catalog, [], new Dictionary<ulong, string> { [TargetGuid] = ClassPaths.Actor }));
        (string addFn, Dictionary<string, object?> addParams) = codec.ReadCall(ClassPaths.TaggingComponent, add.Content, RpcDirection.Client);
        Assert.Equal(FunctionNames.ClientAddTag, addFn);
        Assert.Equal(TargetGuid, addParams[PropertyNames.NetGuid]);
        Assert.Equal(TargetGuid, addParams[PropertyNames.Actor]);
        Assert.Equal(offset, addParams[PropertyNames.Offset]);
        Assert.Equal(5.0, addParams[PropertyNames.Ttl]);
        Assert.Equal(location, addParams[PropertyNames.InLocation]);

        (string updFn, Dictionary<string, object?> updParams) = codec.ReadCall(ClassPaths.TaggingComponent, update.Content, RpcDirection.Client);
        Assert.Equal(FunctionNames.ClientUpdateLocation, updFn);
        Assert.Equal(TargetGuid, updParams[PropertyNames.NetGuid]);
        Assert.Equal(location, updParams[PropertyNames.Location]);
    }
}
