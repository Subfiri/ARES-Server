using Ares.Raid.Tests.World;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests;

public sealed class TaggingTetherGrenadeTests
{
    [Fact]
    public void Tagging_grenade_highlight_applies_with_expected_expiry_and_clears_after_ttl()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D atFeet = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        LureTaggingGrenadeDefinition spec = LureTaggingGrenadeCatalog.TaggingGrenade;
        ThrowableDefinition tagging = MakeThrowable(spec, "TaggingGrenade");
        ulong target = session.Player.AiTarget;

        Assert.False(session.Raid.IsTagged(target, worldAt));
        Assert.Null(session.Raid.TaggedUntil(target, worldAt));

        RaidGrenade thrown = session.Raid.Grenades.Throw(
            new RoundShooter(session.Member.Id, 0, 0, atFeet, false),
            tagging,
            atFeet,
            new Vector3D(1, 0, 0),
            radius: 0,
            now: worldAt);

        double detonatedAt = at + 0.15;
        session.Raid.Tick(detonatedAt);
        double worldDetonated = session.Raid.WorldSeconds(detonatedAt);

        Assert.True(thrown.Detonated);
        Assert.True(session.Raid.IsTagged(target, worldDetonated));
        double? until = session.Raid.TaggedUntil(target, worldDetonated);
        Assert.NotNull(until);
        Assert.InRange(until.Value - worldDetonated, spec.TagDurationSeconds!.Value - 0.25, spec.TagDurationSeconds!.Value + 0.25);

        ShooterTag tag = Assert.Single(session.Member.ActiveShooterTags(worldDetonated));
        Assert.Equal(session.Player.Pawn, tag.NetGuid);
        Assert.Equal(spec.TagDurationSeconds.Value, tag.TtlSeconds);

        double expiredAt = detonatedAt + spec.TagDurationSeconds.Value + 0.1;
        session.Raid.Tick(expiredAt);
        double worldExpired = session.Raid.WorldSeconds(expiredAt);

        Assert.False(session.Raid.IsTagged(target, worldExpired));
        Assert.Null(session.Raid.TaggedUntil(target, worldExpired));
        Assert.Empty(session.Member.ActiveShooterTags(worldExpired));
    }

    [Fact]
    public void Tagging_grenade_highlight_encodes_ClientAddTag_and_ClientUpdateLocation_rpc()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D location = session.Member.Motion!.Motion.Position;
        double ttl = LureTaggingGrenadeCatalog.TaggingGrenade.TagDurationSeconds!.Value;
        ulong targetGuid = session.Player.Pawn;

        StableSubobjectContent add = session.Raid.State.AddTag(
            session.Player,
            targetGuid,
            actor: targetGuid,
            offset: default,
            ttlSeconds: ttl,
            location);
        Assert.Equal(session.Player.Tagging, add.Guid);

        Vector3D moved = location with { X = location.X + 250 };
        StableSubobjectContent update = session.Raid.State.UpdateTagLocation(session.Player, targetGuid, moved);
        Assert.Equal(session.Player.Tagging, update.Guid);

        RpcCodec codec = new(new ValueCodec(GameReplication.Catalog, [], new Dictionary<ulong, string> { [targetGuid] = ClassPaths.Actor }));
        (string addFn, Dictionary<string, object?> addParams) = codec.ReadCall(ClassPaths.TaggingComponent, add.Content, RpcDirection.Client);
        Assert.Equal(FunctionNames.ClientAddTag, addFn);
        Assert.Equal(targetGuid, addParams[PropertyNames.NetGuid]);
        Assert.Equal(targetGuid, addParams[PropertyNames.Actor]);
        Assert.Equal(ttl, addParams[PropertyNames.Ttl]);
        Assert.Equal(location, addParams[PropertyNames.InLocation]);

        (string updFn, Dictionary<string, object?> updParams) = codec.ReadCall(ClassPaths.TaggingComponent, update.Content, RpcDirection.Client);
        Assert.Equal(FunctionNames.ClientUpdateLocation, updFn);
        Assert.Equal(targetGuid, updParams[PropertyNames.NetGuid]);
        Assert.Equal(moved, updParams[PropertyNames.Location]);
    }

    [Fact]
    public void Tether_grenade_breaks_when_target_moves_beyond_break_length()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D anchor = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        LureTaggingGrenadeDefinition spec = LureTaggingGrenadeCatalog.TetherGrenade;
        ThrowableDefinition tether = MakeThrowable(spec, "TetherGrenade");

        RaidGrenade thrown = session.Raid.Grenades.Throw(
            new RoundShooter(session.Member.Id, 0, 0, anchor, false),
            tether,
            anchor,
            new Vector3D(1, 0, 0),
            radius: 0,
            now: worldAt);

        double detonatedAt = at + 0.15;
        session.Raid.Tick(detonatedAt);

        Assert.True(thrown.Detonated);
        ActiveTether link = Assert.Single(session.Raid.ActiveTethers);
        Assert.Equal(session.Player.AiTarget, link.Target);
        Assert.Equal(spec.TetherConfig!.BreakLength, link.BreakLength);

        Vector3D beyondBreak = anchor with { X = anchor.X + link.BreakLength + 50 };
        session.Input(frame, frame + 1, position: beyondBreak);
        double afterMove = detonatedAt + 0.05;
        session.Service(afterMove);
        session.Raid.Tick(afterMove);

        Assert.Empty(session.Raid.ActiveTethers);
    }

    [Fact]
    public void Tether_grenade_breaks_immediately_when_tethered_raider_dies()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D anchor = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        LureTaggingGrenadeDefinition spec = LureTaggingGrenadeCatalog.TetherGrenade;
        ThrowableDefinition tether = MakeThrowable(spec, "TetherGrenade");

        RaidGrenade thrown = session.Raid.Grenades.Throw(
            new RoundShooter(session.Member.Id, 0, 0, anchor, false),
            tether,
            anchor,
            new Vector3D(1, 0, 0),
            radius: 0,
            now: worldAt);

        double detonatedAt = at + 0.15;
        session.Raid.Tick(detonatedAt);

        Assert.True(thrown.Detonated);
        Assert.Single(session.Raid.ActiveTethers);

        Assert.True(session.Member.Vitals.Kill());
        session.Raid.Tick(detonatedAt + 0.05);

        Assert.Empty(session.Raid.ActiveTethers);
    }

    private static ThrowableDefinition MakeThrowable(LureTaggingGrenadeDefinition spec, string folder) => new(
        spec.TechnicalName,
        $"/Game/Pioneer/Items/Throwable/{folder}/BP_Item_Throwable_{folder}.BP_Item_Throwable_{folder}_C",
        0,
        $"{spec.ActorPath}.BP_WItem_Throwable_{folder}_C",
        RemoteTrigger: false,
        ThrowingDuration: 1,
        MaxLaunchVelocity: 2160,
        LowestLaunchVelocityFactor: 0.05,
        SpawnOnThrow: true,
        TriggerType: "Start",
        FuseSeconds: 0.1);
}
