using System.Numerics;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Game;

public sealed class BulletEffectTests
{
    private static readonly NetFieldTable s_table = new(GameReplication.Catalog, BulletProxyCall.ComponentClass);

    [Fact]
    public void The_writers_follow_the_schema()
    {
        NetField spawn = s_table.Field(BulletSpawnEffect.Function).RequireDirection(RpcDirection.Client);
        Assert.Equal(["ProjectileClass", "CompressedSpawn", "TraceChannel", "FiredBy"], spawn.Function!.Parameters.Select(Name));
        PropertyDefinition data = GameReplication.Catalog.Property(spawn.Function.Parameters[1]);
        Assert.Equal(["StartLocation", "Velocity", "Range", "GravityMod"],
            data.Children.Select(GameReplication.Catalog.Property).OrderBy(member => member.LayoutIndex).Select(member => member.Name));
        NetField hit = s_table.Field(BulletHitEffect.Function).RequireDirection(RpcDirection.Client);
        Assert.Equal(["Data"], hit.Function!.Parameters.Select(Name));
        Assert.Equal((2, 5), (spawn.Index, hit.Index));
        Assert.Equal(["ProjectileClass", "ImpactPoint", "ImpactNormal", "Direction", "PhysicalMaterial", "bMainHit", "bFriendlyFire"],
            GameReplication.Catalog.Property(hit.Function.Parameters[0]).Children.Select(GameReplication.Catalog.Property).OrderBy(member => member.LayoutIndex).Select(member => member.Name));
    }

    [Fact]
    public void A_wasp_bullet_codes_as_official_sends_it()
    {
        BulletSpawnEffect bullet = new(new NetObjectReference(5273), new Vector3(441925.0625f, 559213.0625f, -39362.0234375f),
            new Vector3(39550.59765625f, 680.219970703125f, 5940.3427734375f), 80000f, 1f, GameCollisionChannels.AiTraceProjectile, new NetObjectReference(11922));

        BitWriter writer = new();
        bullet.WriteParameters(writer);

        Assert.Equal(("67a48a225f23451b22241908671c67fa691c5138a810f98ae6160100711e010000fee496e802", 298L), (Convert.ToHexStringLower(writer.ToArray()), writer.Length));
        Assert.Equal(bullet, BulletSpawnEffect.Read(RoundTrip(bullet.ToBlock())));
    }

    [Fact]
    public void A_hit_effect_ends_with_the_friendly_fire_flag()
    {
        BulletHitEffect hit = new(new BulletHitData(new NetObjectReference(5633), new Vector3D(443376, 561701, -37722), (63, -74), (-26, 19), new NetObjectReference(4969), true, false));

        BitWriter writer = new();
        hit.WriteParameters(writer);

        Assert.Equal(("07b0aaf0c3a6441299b2fd1f5bf38969a600", 137L), (Convert.ToHexStringLower(writer.ToArray()), writer.Length));
        Assert.Equal(hit, BulletHitEffect.Read(RoundTrip(hit.ToBlock())));
    }

    [Fact]
    public void Zero_parameters_are_left_out_and_read_back_as_zero()
    {
        BulletSpawnEffect bullet = new(NetObjectReference.None, Vector3.Zero, Vector3.UnitX, 100f, 0f, CollisionChannel.WorldStatic, NetObjectReference.None);

        BitWriter writer = new();
        bullet.WriteParameters(writer);

        Assert.Equal(1 + 1 + 256 + 1 + 1, writer.Length);
        Assert.Equal(bullet, BulletSpawnEffect.Read(RoundTrip(bullet.ToBlock())));
    }

    [Fact]
    public void Malformed_effects_are_refused()
    {
        BulletSpawnEffect bullet = new(NetObjectReference.None, Vector3.Zero, new Vector3(float.NaN, 0, 0), 1f, 1f, CollisionChannel.Pawn, NetObjectReference.None);
        Assert.Throws<InvalidPacketException>(() => bullet.WriteParameters(new BitWriter()));
        Assert.Throws<InvalidPacketException>(() => (bullet with { Velocity = Vector3.Zero, TraceChannel = (CollisionChannel)64 }).WriteParameters(new BitWriter()));

        ActorFieldPayload hitPayload = RoundTrip(new BulletHitEffect(BulletHitData.None).ToBlock());
        Assert.Throws<InvalidPacketException>(() => BulletSpawnEffect.Read(hitPayload));
    }

    private static string Name(string path) => path[(path.LastIndexOf('.') + 1)..];

    private static ActorFieldPayload RoundTrip(ActorContentBlock block)
    {
        BitReader reader = new(block.Payload, block.PayloadBits);
        ActorFieldPayload payload = ActorFieldPayload.Read(reader, s_table.Count);
        Assert.Equal(0, reader.Remaining);
        return payload;
    }
}
