using System.Numerics;
using System.Text.Json;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>Server-side throw, ballistic flight, fuse countdown, impact detonation, and cleanup for throwables.</summary>
public sealed class ThrowableTests
{
    private static readonly RoundShooter s_owner = new(42, 1, 0, new Vector3D(0, 0, 100), false);
    private static readonly Lazy<Dictionary<string, (long AssetId, ItemCategory Category)>> s_usableItems = new(LoadUsableItems, LazyThreadSafetyMode.ExecutionAndPublication);

    [Theory]
    [InlineData("DA_Item_BasicStickyGrenade", 753263571L)]
    [InlineData("DA_Item_DoTGrenade", 697558734L)]
    [InlineData("DA_Item_HEGrenade", 787027311L)]
    [InlineData("DA_Item_SmokeGrenade", 984123027L)]
    [InlineData("DA_Item_StunGrenade", -2035840261L)]
    [InlineData("DA_Item_Throwable_ImpactGrenade_Small", 877778759L)]
    [InlineData("DA_Item_Throwable_ShrapnelGrenade", 2121538320L)]
    [InlineData("DA_Item_Throwable_StaminaDoTGrenade", 866643291L)]
    public void Real_grenade_items_load_as_throwables(string name, long assetId)
    {
        Assert.SkipUnless(RealGameData.IsConfigured, RealGameData.SkipReason);
        Assert.True(s_usableItems.Value.TryGetValue(name, out (long AssetId, ItemCategory Category) item));
        Assert.Equal(assetId, item.AssetId);
        Assert.Equal(ItemCategory.Throwable, item.Category);
    }

    [Fact]
    public void Fuse_grenade_falls_under_gravity_and_detonates_once_at_fuse_time()
    {
        List<RaidThrowable> detonated = [];
        WorldThrowables throwables = new(collision: null, detonated.Add);
        ThrowableSpec spec = new("DA_Item_HEGrenade", 787027311L, FuseSeconds: 2.0, DetonateOnImpact: false);

        RaidThrowable thrown = throwables.Throw(s_owner, spec, new Vector3D(0, 0, 500), new Vector3D(600, 0, 300), world: 10.0);
        Assert.Equal(ThrowablePhase.Flying, thrown.Phase);
        Assert.Single(throwables.Live);

        throwables.Advance(11.0);
        Assert.Empty(detonated);
        RaidThrowable midFlight = throwables.All[thrown.Index];
        Assert.True(midFlight.Location.X > 500);
        Assert.InRange(midFlight.Location.Z, 280, 320);

        throwables.Advance(11.99);
        Assert.Empty(detonated);

        throwables.Advance(12.0);
        RaidThrowable blast = Assert.Single(detonated);
        Assert.Equal(ThrowablePhase.Detonated, blast.Phase);
        Assert.Equal(12.0, blast.Since, 6);
        Assert.Empty(throwables.Live);

        // Advancing further does not detonate it again.
        throwables.Advance(15.0);
        Assert.Single(detonated);
    }

    [Fact]
    public void Impact_grenade_detonates_on_surface_contact()
    {
        List<RaidThrowable> detonated = [];
        CollisionWorld floor = FlatFloor(z: 0);
        WorldThrowables throwables = new(floor, detonated.Add);
        ThrowableSpec spec = new("DA_Item_Throwable_ImpactGrenade_Small", 877778759L, FuseSeconds: 10.0, DetonateOnImpact: true, Radius: 10);

        RaidThrowable thrown = throwables.Throw(s_owner, spec, new Vector3D(0, 0, 200), new Vector3D(0, 0, 0), world: 5.0);
        throwables.Advance(6.0);

        RaidThrowable blast = Assert.Single(detonated);
        Assert.Equal(thrown.Index, blast.Index);
        Assert.True(blast.Impacted);
        Assert.Equal(ThrowablePhase.Detonated, blast.Phase);
        Assert.InRange(blast.Location.Z, 0, 20);
        Assert.Empty(throwables.Live);
    }

    [Fact]
    public void Manual_detonation_fires_once_and_ignores_unknown_or_already_gone_indices()
    {
        List<RaidThrowable> detonated = [];
        WorldThrowables throwables = new(collision: null, detonated.Add);
        ThrowableSpec spec = new("DA_Item_StickyRemoteGrenade", -853193179L, FuseSeconds: null, DetonateOnImpact: false);

        RaidThrowable thrown = throwables.Throw(s_owner, spec, new Vector3D(10, 20, 30), new Vector3D(0, 0, 0), world: 1.0);
        Assert.False(throwables.Detonate(-1, 2.0));
        Assert.False(throwables.Detonate(99, 2.0));
        Assert.True(throwables.Detonate(thrown.Index, 2.5));
        Assert.False(throwables.Detonate(thrown.Index, 3.0));

        RaidThrowable blast = Assert.Single(detonated);
        Assert.Equal(2.5, blast.Since, 6);
        Assert.Empty(throwables.Live);
    }

    [Fact]
    public void Evicts_oldest_when_max_live_is_reached_and_removes_expired_items()
    {
        List<RaidThrowable> detonated = [];
        WorldThrowables throwables = new(collision: null, detonated.Add, maxLive: 2);
        ThrowableSpec glow = new("DA_Item_Throwable_Glowstick_Blue", -1411069838L, FuseSeconds: null, DetonateOnImpact: false, MaxLifetimeSeconds: 5.0);

        RaidThrowable first = throwables.Throw(s_owner, glow, default, default, world: 0);
        RaidThrowable second = throwables.Throw(s_owner, glow, default, default, world: 1);
        RaidThrowable third = throwables.Throw(s_owner, glow, default, default, world: 2);

        Assert.Equal(ThrowablePhase.Removed, throwables.All[first.Index].Phase);
        Assert.Equal([second.Index, third.Index], throwables.Live);

        throwables.Advance(6.0);
        Assert.Equal(ThrowablePhase.Removed, throwables.All[second.Index].Phase);
        Assert.Equal([third.Index], throwables.Live);
        Assert.Empty(detonated);
    }

    [Fact]
    public void Raid_world_throws_and_advances_throwable_via_tick()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        List<RaidThrowable> detonated = [];
        session.Raid.ThrowableDetonated += detonated.Add;

        ThrowableSpec spec = new("DA_Item_HEGrenade", 787027311L, FuseSeconds: 1.5, DetonateOnImpact: false);
        session.Raid.Tick(at);
        RaidThrowable thrown = session.Raid.ThrowItem(session.Member, spec, new Vector3D(0, 0, 200), new Vector3D(300, 0, 100), at);

        session.Raid.Tick(at + 1.0);
        Assert.Empty(detonated);

        session.Raid.Tick(at + 1.6);
        RaidThrowable blast = Assert.Single(detonated);
        Assert.Equal(thrown.Index, blast.Index);
        Assert.Equal(session.Member.Id, blast.Owner.Id);
    }

    private static Dictionary<string, (long AssetId, ItemCategory Category)> LoadUsableItems()
    {
        // Read usable-items.json directly so this check does not load unrelated menu/augment tables.
        string path = Path.Combine(RealGameData.Directory!, GameTables.UsableItems);
        using FileStream stream = File.OpenRead(path);
        using JsonDocument document = JsonDocument.Parse(stream);
        Dictionary<string, (long AssetId, ItemCategory Category)> items = new(StringComparer.Ordinal);
        foreach (JsonElement entry in document.RootElement.EnumerateArray())
        {
            string name = entry.GetProperty("technicalName").GetString()!;
            long assetId = entry.GetProperty("assetId").GetInt64();
            ItemCategory category = (ItemCategory)entry.GetProperty("category").GetInt32();
            items[name] = (assetId, category);
        }

        return items;
    }

    private static CollisionWorld FlatFloor(double z)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        CollisionBody box = SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(5000, 5000, 20))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        builder.AddPlacement(builder.AddBody(box), cell, SyntheticMaps.At(0, 0, z - 20), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        return new CollisionWorld(builder.Build());
    }
}
