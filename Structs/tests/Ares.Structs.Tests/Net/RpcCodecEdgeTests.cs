using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Net;

public sealed class RpcCodecEdgeTests
{
    private const string ActorClass = "/Script/Engine.Actor";
    private const string TestClass = "/Script/Test.RpcEdgeActor";

    [Theory]
    [InlineData(0UL)]
    [InlineData(20UL)]
    public void Weak_object_parameters_round_trip(ulong target)
    {
        RpcCodec codec = Codec(
            properties:
            [
                new PropertyDefinition($"{TestClass}.ServerWeak.Target", PropertyKind.WeakObjectProperty, "TWeakObjectPtr<AActor>", PropertyFlags.Parameter)
                {
                    TypePath = ActorClass,
                },
            ],
            functions:
            [
                new FunctionSchema("ServerWeak", FunctionFlags.Net | FunctionFlags.NetServer, [$"{TestClass}.ServerWeak.Target"]),
            ],
            mappedObjects: new Dictionary<ulong, string> { [20UL] = ActorClass });

        ActorContentBlock block = codec.Call(TestClass, "ServerWeak", new Dictionary<string, object?> { ["Target"] = target }, RpcDirection.Server);
        (string name, Dictionary<string, object?> parameters) = codec.ReadCall(TestClass, block, RpcDirection.Server);

        Assert.Equal("ServerWeak", name);
        Assert.Equal(target, parameters["Target"]);
    }

    [Fact]
    public void Present_native_struct_parameters_without_registered_defaults_round_trip()
    {
        DateTime timestamp = new(2026, 12, 27, 9, 30, 0, DateTimeKind.Utc);
        TenancyUserId tenancyId = new(424242UL);
        UniqueNetId netId = new(1, "abcdef", "", Encoded: true, Padded: false);

        RpcCodec codec = Codec(
            properties:
            [
                new PropertyDefinition($"{TestClass}.ClientNative.When", PropertyKind.StructProperty, "FDateTime", PropertyFlags.Parameter)
                {
                    TypePath = ValueCodec.DateTimeStruct,
                    StructFlags = StructFlags.NetSerializeNative,
                },
                new PropertyDefinition($"{TestClass}.ClientNative.User", PropertyKind.StructProperty, "FTenancyUserId", PropertyFlags.Parameter)
                {
                    TypePath = ValueCodec.TenancyUserIdStruct,
                    StructFlags = StructFlags.NetSerializeNative,
                },
                new PropertyDefinition($"{TestClass}.ClientNative.Player", PropertyKind.StructProperty, "FUniqueNetIdRepl", PropertyFlags.Parameter)
                {
                    TypePath = ValueCodec.UniqueNetIdStruct,
                    StructFlags = StructFlags.NetSerializeNative,
                },
                new PropertyDefinition($"{TestClass}.ClientNative.Pos", PropertyKind.StructProperty, "FVector_NetQuantize", PropertyFlags.Parameter)
                {
                    TypePath = ValueCodec.QuantizedVectorStruct,
                    StructFlags = StructFlags.NetSerializeNative,
                },
            ],
            functions:
            [
                new FunctionSchema(
                    "ClientNative",
                    FunctionFlags.Net | FunctionFlags.NetClient,
                    [
                        $"{TestClass}.ClientNative.When",
                        $"{TestClass}.ClientNative.User",
                        $"{TestClass}.ClientNative.Player",
                        $"{TestClass}.ClientNative.Pos",
                    ]),
            ]);

        Dictionary<string, object?> args = new()
        {
            ["When"] = timestamp,
            ["User"] = tenancyId,
            ["Player"] = netId,
            ["Pos"] = new Vector3D(10, -20, 30),
        };

        ActorContentBlock block = codec.Call(TestClass, "ClientNative", args, RpcDirection.Client);
        (string name, Dictionary<string, object?> decoded) = codec.ReadCall(TestClass, block, RpcDirection.Client);

        Assert.Equal("ClientNative", name);
        Assert.Equal(timestamp, decoded["When"]);
        Assert.Equal(tenancyId, decoded["User"]);
        Assert.Equal(netId, decoded["Player"]);
        Assert.Equal(new Vector3D(10, -20, 30), decoded["Pos"]);
    }

    [Fact]
    public void Absent_native_struct_without_registered_default_still_throws()
    {
        RpcCodec codec = Codec(
            properties:
            [
                new PropertyDefinition($"{TestClass}.ClientNative.When", PropertyKind.StructProperty, "FDateTime", PropertyFlags.Parameter)
                {
                    TypePath = ValueCodec.DateTimeStruct,
                    StructFlags = StructFlags.NetSerializeNative,
                },
            ],
            functions:
            [
                new FunctionSchema("ClientNative", FunctionFlags.Net | FunctionFlags.NetClient, [$"{TestClass}.ClientNative.When"]),
            ]);

        ActorContentBlock block = codec.Call(TestClass, "ClientNative", new Dictionary<string, object?> { ["When"] = null }, RpcDirection.Client);
        Assert.Throws<InvalidPacketException>(() => codec.ReadCall(TestClass, block, RpcDirection.Client));
    }

    [Fact]
    public void Plain_struct_array_parameter_enforces_max_element_count()
    {
        const string ElementPath = $"{TestClass}.ServerItems.Items.Items";
        const string MemberPath = "/Script/Test.ItemEntry.Id";

        RpcCodec codec = Codec(
            properties:
            [
                new PropertyDefinition(MemberPath, PropertyKind.IntProperty, "int32", PropertyFlags.None),
                new PropertyDefinition(ElementPath, PropertyKind.StructProperty, "FItemEntry", PropertyFlags.None)
                {
                    Children = [MemberPath],
                },
                new PropertyDefinition($"{TestClass}.ServerItems.Items", PropertyKind.ArrayProperty, "TArray<FItemEntry>", PropertyFlags.Parameter)
                {
                    Inner = ElementPath,
                },
            ],
            functions:
            [
                new FunctionSchema("ServerItems", FunctionFlags.Net | FunctionFlags.NetServer, [$"{TestClass}.ServerItems.Items"]),
            ]);

        object?[] maxAllowed = [.. Enumerable.Range(0, PropertyCodec.MaxArrayElements).Select(object? (i) => new Dictionary<string, object?> { ["Id"] = i })];
        ActorContentBlock block = codec.Call(TestClass, "ServerItems", new Dictionary<string, object?> { ["Items"] = maxAllowed }, RpcDirection.Server);
        (_, Dictionary<string, object?> decoded) = codec.ReadCall(TestClass, block, RpcDirection.Server);
        Assert.Equal(PropertyCodec.MaxArrayElements, Assert.IsType<object[]>(decoded["Items"]).Length);

        object?[] tooMany = [.. Enumerable.Range(0, PropertyCodec.MaxArrayElements + 1).Select(object? (i) => new Dictionary<string, object?> { ["Id"] = i })];
        Assert.Throws<InvalidPacketException>(() =>
            codec.Call(TestClass, "ServerItems", new Dictionary<string, object?> { ["Items"] = tooMany }, RpcDirection.Server));
    }

    private static RpcCodec Codec(
        PropertyDefinition[] properties,
        FunctionSchema[] functions,
        IReadOnlyDictionary<ulong, string>? mappedObjects = null)
    {
        ClassSchema actor = new(ActorClass, ClassFlags.Native | ClassFlags.ReplicationDataIsSetUp, null, [], [], 1);
        ClassSchema test = new(TestClass, ClassFlags.Native | ClassFlags.ReplicationDataIsSetUp, ActorClass, [], functions, 2);
        ReplicationCatalog catalog = new(properties, [actor, test], []);
        return new RpcCodec(new ValueCodec(catalog, [], mappedObjects));
    }
}
