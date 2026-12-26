using System.Numerics;
using System.Text.Json;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Server-side throw, ballistic flight, trigger modes (fuse, impact, sticky, remote), and cleanup for throwables.</summary>
public sealed class ThrowableTests
{
    private static readonly RoundShooter s_owner = new(42, 1, 0, new Vector3D(0, 0, 100), false);
    private static readonly ThrowableRules s_rules = new(MaxLive: 64, Radius: 10, Bounciness: 0.4, Friction: 0.3);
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
        WorldThrowables throwables = new(collision: null, s_rules, detonated.Add);
        ThrowableSpec spec = new("DA_Item_HEGrenade", 787027311L, ThrowableTrigger.Fuse, FuseSeconds: 2.0, BlastRadius: 750, Damage: 80);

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
        Assert.Equal(750, blast.Spec.BlastRadius);
        Assert.Equal(80, blast.Spec.Damage);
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
        WorldThrowables throwables = new(floor, s_rules, detonated.Add);
        ThrowableSpec spec = new("DA_Item_Throwable_ImpactGrenade_Small", 877778759L, ThrowableTrigger.Impact, FuseSeconds: 10.0, Radius: 10);

        RaidThrowable thrown = throwables.Throw(s_owner, spec, new Vector3D(0, 0, 200), new Vector3D(0, 0, 0), world: 5.0);
        throwables.Advance(6.0);

        RaidThrowable blast = Assert.Single(detonated);
        Assert.Equal(thrown.Index, blast.Index);
        Assert.True(blast.Impacted);
        Assert.NotNull(blast.ImpactedAt);
        Assert.Equal(ThrowablePhase.Detonated, blast.Phase);
        Assert.InRange(blast.Location.Z, 0, 20);
        Assert.Empty(throwables.Live);
    }

    [Fact]
    public void Sticky_grenade_attaches_on_impact_and_detonates_after_delay()
    {
        List<RaidThrowable> detonated = [];
        CollisionWorld floor = FlatFloor(z: 0);
        WorldThrowables throwables = new(floor, s_rules, detonated.Add);
        ThrowableSpec spec = new("DA_Item_BasicStickyGrenade", 753263571L, ThrowableTrigger.Sticky, FuseSeconds: null, DetonationDelaySeconds: 1.5);

        RaidThrowable thrown = throwables.Throw(s_owner, spec, new Vector3D(0, 0, 200), new Vector3D(0, 0, 0), world: 10.0);
        throwables.Advance(11.0);

        Assert.Empty(detonated);
        RaidThrowable stuck = throwables.All[thrown.Index];
        Assert.Equal(ThrowablePhase.Attached, stuck.Phase);
        Assert.True(stuck.Impacted);
        Assert.True(stuck.Attached);
        Assert.NotNull(stuck.ImpactedAt);
        Assert.Equal(default, stuck.Velocity);

        throwables.Advance(stuck.ImpactedAt.Value + 1.49);
        Assert.Empty(detonated);

        throwables.Advance(stuck.ImpactedAt.Value + 1.51);
        RaidThrowable blast = Assert.Single(detonated);
        Assert.Equal(thrown.Index, blast.Index);
        Assert.True(blast.Attached);
        Assert.Equal(stuck.ImpactedAt.Value + 1.5, blast.Since, 6);
        Assert.Empty(throwables.Live);
    }

    [Fact]
    public void Remote_grenade_attaches_arms_and_waits_for_player_detonation()
    {
        List<RaidThrowable> detonated = [];
        CollisionWorld floor = FlatFloor(z: 0);
        WorldThrowables throwables = new(floor, s_rules, detonated.Add);
        ThrowableSpec spec = new("DA_Item_StickyRemoteGrenade", -853193179L, ThrowableTrigger.Remote, FuseSeconds: 1.0);

        RaidThrowable thrown = throwables.Throw(s_owner, spec, new Vector3D(0, 0, 200), new Vector3D(0, 0, 0), world: 1.0);
        throwables.Advance(10.0);

        Assert.Empty(detonated);
        RaidThrowable armed = throwables.All[thrown.Index];
        Assert.Equal(ThrowablePhase.Attached, armed.Phase);
        Assert.True(armed.Attached);
        Assert.True(armed.Armed);

        Assert.False(throwables.Detonate(-1, 10.5));
        Assert.False(throwables.Detonate(99, 10.5));
        Assert.True(throwables.Detonate(thrown.Index, 10.5));
        Assert.False(throwables.Detonate(thrown.Index, 11.0));

        RaidThrowable blast = Assert.Single(detonated);
        Assert.Equal(10.5, blast.Since, 6);
        Assert.Empty(throwables.Live);
    }

    [Fact]
    public void Spec_from_definition_maps_extracted_fields()
    {
        JumpMineBlast blast = new(
            new BlastArea("/Game/Test/Target_HE.Target_HE_C", 750, [], true),
            HurtsOwner: true,
            Effects: [],
            Damage: new ArcAttackDamage(ArcDamageType.Explosive, 80));
        ThrowableDefinition he = new(
            "DA_Item_HEGrenade",
            "/Game/Test/BP_HE.BP_HE_C",
            787027311L,
            "/Game/Test/BP_HE_Actor.BP_HE_Actor_C",
            RemoteTrigger: false,
            ThrowingDuration: 0.4,
            MaxLaunchVelocity: 2200,
            LowestLaunchVelocityFactor: 0.5,
            SpawnOnThrow: true,
            FuseSeconds: 3.0,
            Blast: blast);

        ThrowableSpec spec = ThrowableSpec.FromDefinition(he);
        Assert.Equal("DA_Item_HEGrenade", spec.TechnicalName);
        Assert.Equal(787027311L, spec.AssetId);
        Assert.Equal(ThrowableTrigger.Fuse, spec.Trigger);
        Assert.Equal(3.0, spec.FuseSeconds);
        Assert.Equal(750, spec.BlastRadius);
        Assert.Equal(80, spec.Damage);

        ThrowableDefinition remote = he with { TechnicalName = "DA_Item_StickyRemoteGrenade", RemoteTrigger = true };
        ThrowableSpec remoteSpec = ThrowableSpec.FromDefinition(remote);
        Assert.Equal(ThrowableTrigger.Remote, remoteSpec.Trigger);
        Assert.Null(remoteSpec.FuseSeconds);
    }

    [Fact]
    public void Evicts_oldest_when_max_live_is_reached_and_removes_expired_items()
    {
        List<RaidThrowable> detonated = [];
        WorldThrowables throwables = new(collision: null, s_rules with { MaxLive = 2 }, detonated.Add);
        ThrowableSpec glow = new("DA_Item_Throwable_Glowstick_Blue", -1411069838L, ThrowableTrigger.Fuse, FuseSeconds: null, MaxLifetimeSeconds: 5.0);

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

        ThrowableSpec spec = new("DA_Item_HEGrenade", 787027311L, ThrowableTrigger.Fuse, FuseSeconds: 1.5, BlastRadius: 750, Damage: 80);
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
