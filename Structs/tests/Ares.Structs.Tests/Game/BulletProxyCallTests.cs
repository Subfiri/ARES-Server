using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Tests.Net;

namespace Ares.Structs.Tests.Game;

public sealed class BulletProxyCallTests
{
    private static readonly NetFieldTable s_table = new(GameReplication.Catalog, BulletProxyCall.ComponentClass);

    [Theory]
    [InlineData(FunctionNames.ServerHandleClientHit, new[] { PropertyNames.Hit, PropertyNames.RangeLeft, PropertyNames.Id })]
    [InlineData(FunctionNames.ServerHandleClientHitOnPawn, new[] { PropertyNames.Hit, PropertyNames.RangeLeft, PropertyNames.Id, PropertyNames.PawnLocation, PropertyNames.PawnTimestamp })]
    [InlineData(FunctionNames.ServerHandleClientPenetrationHits, new[] { PropertyNames.Hits, PropertyNames.ActorData, PropertyNames.RangeLeft, PropertyNames.Id })]
    [InlineData(FunctionNames.ServerHandleClientBreak, new[] { PropertyNames.Data, PropertyNames.Breakable, PropertyNames.TraceStart })]
    public void The_decoder_reads_the_parameters_in_schema_order(string function, string[] parameters)
    {
        NetField field = s_table.Field(function).RequireDirection(RpcDirection.Server);
        Assert.Equal(parameters, field.Function!.Parameters.Select(path => path[(path.LastIndexOf('.') + 1)..]));
        Assert.True(BulletProxyCall.IsDecoded(function));
    }

    [Fact]
    public void A_pawn_hit_round_trips()
    {
        HitResult hit = HitResultTests.FullHit();
        BulletHitReport report = new(FunctionNames.ServerHandleClientHitOnPawn, 9, 197597f, [hit], [new BulletHitActor(hit.HitObject.Actor, new Vector3D(445203.5, 564206.25, -36972), 304.14f)]);

        BulletHitReport read = Assert.IsType<BulletHitReport>(RoundTrip(report));

        Assert.Equal((report.Function, 9, 197597f), (read.Function, read.Id, read.RangeLeft));
        Assert.Equal(hit.Component, Assert.Single(read.Hits).Component);
        Assert.Equal(report.Actors[0], Assert.Single(read.Actors));
    }

    [Fact]
    public void A_world_hit_round_trips_and_absent_numbers_read_as_zero()
    {
        HitResult hit = new() { BlockingHit = true, ImpactPoint = new Vector3D(1, 2, 3), TraceEnd = new Vector3D(10, 0, 0) };
        BulletHitReport report = new(FunctionNames.ServerHandleClientHit, 0, 0f, [hit], []);

        BulletHitReport read = Assert.IsType<BulletHitReport>(RoundTrip(report, out long bits));

        Assert.Equal((0, 0f, new Vector3D(1, 2, 3)), (read.Id, read.RangeLeft, Assert.Single(read.Hits).ImpactPoint));
        Assert.Empty(read.Actors);
        BitWriter hitBits = new();
        hit.Write(hitBits);
        Assert.Equal(1 + hitBits.Length + 2, bits);
    }

    [Fact]
    public void Penetration_hits_round_trip()
    {
        HitResult first = HitResultTests.FullHit();
        HitResult second = first with { HitObject = ActorInstanceHandle.Of(0x10000020), Component = new NetObjectReference(0x10000022), Time = 0.75f };
        BulletHitActor[] actors = [new(first.HitObject.Actor, new Vector3D(1, 2, 3), 10f), new(second.HitObject.Actor, new Vector3D(-4, 5, -6), 10.5f)];
        BulletHitReport report = new(FunctionNames.ServerHandleClientPenetrationHits, 41, 1234.5f, [first, second], actors);

        BulletHitReport read = Assert.IsType<BulletHitReport>(RoundTrip(report));

        Assert.Equal((41, 1234.5f), (read.Id, read.RangeLeft));
        Assert.Equal([first.HitObject, second.HitObject], read.Hits.Select(hit => hit.HitObject));
        Assert.Equal(actors, read.Actors);
    }

    [Fact]
    public void A_break_round_trips()
    {
        BulletHitData data = new(new NetObjectReference(0x3001), new Vector3D(100, -200, 300), (12, -5), (-128, 127), new NetObjectReference(5427), true, true);
        BulletBreakReport report = new(data, new NetObjectReference(NetObjectReference.PathGuid, new NetObjectReference(0x5003), "Breakable", 0xABCDU), new Vector3D(0.5, 1.5, -2.5));

        BulletBreakReport read = Assert.IsType<BulletBreakReport>(RoundTrip(report));

        Assert.Equal(report, read);
    }

    [Fact]
    public void Malformed_calls_are_rejected()
    {
        int hitIndex = s_table.Field(FunctionNames.ServerHandleClientHit).Index;
        Assert.Throws<InvalidPacketException>(() => BulletProxyCall.Read(FunctionNames.ServerHandleClientHit, new ActorFieldPayload(hitIndex, [0x01], 3)));
        Assert.Throws<InvalidPacketException>(() => BulletProxyCall.Read(FunctionNames.ClientSpawnHitEffect, new ActorFieldPayload(0, [], 0)));

        BulletHitReport report = new(FunctionNames.ServerHandleClientHit, 1, 1f, [new HitResult()], []);
        BitWriter writer = new();
        report.WriteParameters(writer);
        writer.WriteBit(true);
        Assert.Throws<InvalidPacketException>(() => BulletProxyCall.Read(report.Function, new ActorFieldPayload(hitIndex, writer.ToArray(), writer.Length)));

        Assert.Throws<InvalidPacketException>(() => new BulletHitReport(FunctionNames.ServerHandleClientHitOnPawn, 1, 1f, [new HitResult()], []).WriteParameters(new BitWriter()));
    }

    private static BulletProxyCall RoundTrip(BulletProxyCall call) => RoundTrip(call, out _);

    private static BulletProxyCall RoundTrip(BulletProxyCall call, out long bits)
    {
        // Through a content block, as the client sends it to the component.
        BitWriter parameters = new();
        call.WriteParameters(parameters);
        bits = parameters.Length;
        BitWriter block = new();
        new ActorFieldPayload(s_table.Field(call.Function).Index, parameters.ToArray(), parameters.Length).Write(block, s_table.Count);

        BitReader reader = new(block.ToArray(), block.Length);
        ActorFieldPayload payload = ActorFieldPayload.Read(reader, s_table.Count);
        Assert.Equal(0, reader.Remaining);
        return BulletProxyCall.Read(s_table.FieldAt(payload.Index).Name, payload);
    }
}
