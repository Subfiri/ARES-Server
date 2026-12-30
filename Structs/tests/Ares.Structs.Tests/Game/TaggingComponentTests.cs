using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Game;

public sealed class TaggingComponentTests
{
    private const ulong Target = 13302;

    private static readonly RpcCodec s_codec = new(new ValueCodec(GameReplication.Catalog, [], new Dictionary<ulong, string> { [Target] = ClassPaths.Actor }));

    [Fact]
    public void The_component_has_the_games_checksum_and_call_numbers()
    {
        NetFieldTable table = s_codec.Fields(ClassPaths.TaggingComponent);

        Assert.Equal(3400199742U, GameReplication.Catalog.Class(ClassPaths.TaggingComponent).Checksum);
        Assert.Equal((4, 2, 3), (table.Count, table.Field(FunctionNames.ClientAddTag).Index, table.Field(FunctionNames.ClientUpdateLocation).Index));
    }

    [Theory]
    [InlineData(Target)]
    [InlineData(0UL)] // The client does not have the target.
    public void A_mark_round_trips(ulong actor)
    {
        AssertRoundTrip(FunctionNames.ClientAddTag, new Dictionary<string, object?>
        {
            [PropertyNames.NetGuid] = Target,
            [PropertyNames.Actor] = actor,
            [PropertyNames.Offset] = new Vector3D(1.5, -2.25, 60),
            [PropertyNames.Ttl] = 5.0,
            [PropertyNames.InLocation] = new Vector3D(468216.5625, 529454.875, -40650.125),
        });
    }

    [Fact]
    public void A_marks_new_location_round_trips()
    {
        ActorContentBlock block = AssertRoundTrip(FunctionNames.ClientUpdateLocation, new Dictionary<string, object?>
        {
            [PropertyNames.NetGuid] = Target,
            [PropertyNames.Location] = new Vector3D(468216.5625, 529454.875, -40650.125),
        });

        // Whether each parameter is there, the 64-bit id and three 64-bit numbers.
        ActorFieldPayload payload = Assert.Single(s_codec.ReadFields(ClassPaths.TaggingComponent, block, RpcDirection.Client)).Payload;
        Assert.Equal(2 + (4 * 64), payload.PayloadBits);
    }

    private static ActorContentBlock AssertRoundTrip(string function, Dictionary<string, object?> parameters)
    {
        ActorContentBlock block = s_codec.Call(ClassPaths.TaggingComponent, function, parameters, RpcDirection.Client);

        (string read, Dictionary<string, object?> decoded) = s_codec.ReadCall(ClassPaths.TaggingComponent, block, RpcDirection.Client);

        Assert.Equal(function, read);
        Assert.Equal(parameters, decoded);
        return block;
    }
}
