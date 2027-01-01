using Ares.Common.Game.Inventory;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Tracker Rounds hit-marking (<c>TaggingTime</c>) on players and ARCs.</summary>
public sealed class TrackerRoundsTests
{
    private const double TaggingSeconds = 5;

    [Fact]
    public void Player_mark_applies_extends_and_expires()
    {
        ScriptedPlayer player = new(loadout: InventoryTests.StandardLoadout());
        RaidPlayer member = player.Member;

        Assert.False(member.IsTagged(0));
        Assert.False(member.MarkTagged(0, 10));
        Assert.False(member.MarkTagged(-1, 10));
        Assert.False(member.MarkTagged(double.NaN, 10));
        Assert.False(member.IsTagged(10));

        Assert.True(member.MarkTagged(TaggingSeconds, 10));
        Assert.True(member.IsTagged(10));
        Assert.True(member.IsTagged(14.999));
        Assert.False(member.IsTagged(15));

        // Re-hitting before expiry extends the deadline without shortening it.
        Assert.True(member.MarkTagged(TaggingSeconds, 12));
        Assert.True(member.IsTagged(15));
        Assert.True(member.IsTagged(16.999));
        Assert.False(member.IsTagged(17));
    }

    [Fact]
    public void Firearm_stats_adds_tagging_time_from_upgrade()
    {
        FirearmDefinition baseGun = TestGameData.Items.Firearms[checked((ushort)TestGameData.Items.FerroI.UsableIndex)];
        WeaponModifiers trackerUpgrade = new(
            new Dictionary<WeaponStat, WeaponStatModifier>
            {
                [WeaponStat.TaggingTime] = new(Add: TaggingSeconds, AddMultiply: 1, Multiply: 1),
            },
            FiringMode: null,
            BlocksSprint: null,
            AiNoise: 0);
        FirearmDefinition trackerGun = baseGun with { Upgrades = [.. baseGun.Upgrades, trackerUpgrade] };

        Assert.Equal(0, FirearmStats.Of(baseGun, 0, []).TaggingSeconds);
        Assert.Equal(TaggingSeconds, FirearmStats.Of(trackerGun, 0, []).TaggingSeconds);
    }

    [Fact]
    public void Player_bullet_with_tagging_time_marks_victim_and_without_does_not()
    {
        ScriptedPlayer shooter = new(loadout: WeaponTests.WithWeapons());
        shooter.Possess();
        ScriptedPlayer victim = new(shooter, 43);
        victim.Possess();

        Vector3D at = victim.Member.Spawn.Location;
        HitResult result = new()
        {
            BlockingHit = true,
            Location = at,
            ImpactPoint = at,
            TraceStart = at with { X = at.X - 1000 },
            TraceEnd = at with { X = at.X + 1000 },
            BoneName = new NetworkName("spine_03", 0),
        };

        BulletHit plainHit = new BulletHit(shooter.Member.Id, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.Player, victim.Player.Pawn, null, result, 19000, at, 10, victim.Member.Id)
            .FromHand(victim.Raid);
        Assert.NotNull(plainHit.Shot);
        Assert.NotNull(shooter.Raid.ApplyPlayerBullet(plainHit));
        Assert.False(victim.Member.IsTagged(shooter.Raid.WorldSeconds(10)));

        FirearmStats plainStats = plainHit.Shot.Stats;
        WeaponModifiers trackerUpgrade = new(
            new Dictionary<WeaponStat, WeaponStatModifier>
            {
                [WeaponStat.TaggingTime] = new(Add: TaggingSeconds, AddMultiply: 1, Multiply: 1),
            },
            FiringMode: null,
            BlocksSprint: null,
            AiNoise: 0);
        FirearmDefinition trackerDef = plainStats.Firearm with { Upgrades = [.. plainStats.Firearm.Upgrades, trackerUpgrade] };
        FirearmStats trackerStats = FirearmStats.Of(trackerDef, plainStats.Quality, []);
        FiredShot trackerShot = new(2, plainHit.Shot.Firearm, trackerStats, trackerStats.Damage, plainHit.Shot.Gun);
        BulletHit trackerHit = plainHit with { BulletId = 2, At = 20, Shot = trackerShot };

        Assert.NotNull(shooter.Raid.ApplyPlayerBullet(trackerHit));
        Assert.True(victim.Member.IsTagged(shooter.Raid.WorldSeconds(20)));
        Assert.True(victim.Member.IsTagged(shooter.Raid.WorldSeconds(20) + 4.9));
        Assert.False(victim.Member.IsTagged(shooter.Raid.WorldSeconds(20) + 5.0));
    }

    [Fact]
    public void Observed_life_sends_status_tagged_on_mark_and_removes_on_expiry()
    {
        ScriptedPlayer player = new(loadout: InventoryTests.StandardLoadout());
        ScriptedPlayer watcher = new(player, 43);
        player.Possess();
        watcher.Possess();
        (_, double at) = player.Settle(30, 101);
        (_, at) = watcher.Settle(30, at);
        watcher.Service(at += 0.1);

        NetGameplayTag tagged = Assert.IsType<NetGameplayTag>(player.Raid.GameData.Data.GameplayTags.Find(GameNames.TaggedTags.Tagged));
        player.Member.MarkTagged(TaggingSeconds, player.Raid.WorldSeconds(at));
        watcher.Service(at += 0.1);
        Assert.Equal((1, 0), (TagChanges(watcher, player, [], [tagged]), TagChanges(watcher, player, [tagged], [])));

        watcher.Service(at + TaggingSeconds);
        Assert.Equal((1, 1), (TagChanges(watcher, player, [], [tagged]), TagChanges(watcher, player, [tagged], [])));
    }

    [Fact]
    public void The_shooter_is_told_where_on_a_raider_the_mark_is()
    {
        ScriptedPlayer shooter = new(loadout: WeaponTests.WithWeapons());
        ScriptedPlayer victim = new(shooter, 43);
        shooter.Possess();
        victim.Possess();
        (_, double at) = victim.Settle(30, 101);
        (_, at) = shooter.Settle(30, at);
        shooter.AcknowledgeSent();
        shooter.Service(at += 0.1);
        shooter.Sent.Clear();

        (Vector3D place, double yaw) = (victim.Member.Motion!.Motion.Position, victim.Member.Motion.Motion.Yaw ?? 0);
        Vector3D offset = new(12, -7, 40);
        Vector3D turned = new Rotator(0, double.RadiansToDegrees(yaw), 0).Rotate(offset);
        Vector3D struck = new(place.X + turned.X, place.Y + turned.Y, place.Z + turned.Z);
        BulletHit hit = TrackerHit(shooter, BulletHitTarget.Player, victim.Player.Pawn, struck, "spine_03", at) with { Victim = victim.Member.Id };
        Assert.NotNull(shooter.Raid.ApplyPlayerBullet(hit));

        ShowComponent(shooter, ref at);
        Dictionary<string, object?> told = Assert.Single(Told(shooter, victim.Player.Pawn, ref at));
        Assert.Equal(victim.Player.Pawn, told[PropertyNames.NetGuid]);
        Assert.Equal(victim.Player.Pawn, told[PropertyNames.Actor]);
        AssertNear(offset, told[PropertyNames.Offset]);
        AssertNear(place, told[PropertyNames.InLocation]);
        Assert.DoesNotContain(victim.Sent, bunch => Calls(victim, bunch, victim.Player.Pawn).Count > 0);
    }

    [Theory]
    [InlineData(nameof(Arcs.Rocketeer))]
    [InlineData(nameof(Arcs.Bombardier))]
    public void The_shooter_is_told_the_place_of_an_arc_its_client_does_not_have(string kind)
    {
        ScriptedPlayer shooter = new(loadout: WeaponTests.WithWeapons());
        shooter.Possess();
        (_, double at) = shooter.Settle(30, 101);
        shooter.AcknowledgeSent();
        shooter.Service(at += 0.1);
        shooter.Sent.Clear();

        WorldArcs arcs = shooter.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.All.Single(type => type.Name.Equals(kind, StringComparison.OrdinalIgnoreCase)), new Vector3D(0, 0, 900000), default)!;
        ArcHealth health = arcs.Health(arc)!;
        Vector3D place = arcs.ShownPose(arc).Location;
        shooter.Raid.BulletHits.Sink!.Hit(TrackerHit(shooter, BulletHitTarget.Arc, arc.Guid, place, health.Model.Parts[health.Model.FramePartId].Bone, at) with { Arc = arc });

        // One that flies goes on after the hit.
        ShowComponent(shooter, ref at);
        Vector3D now = arcs.ShownPose(arc).Location;
        Assert.Equal(kind == nameof(Arcs.Rocketeer), place != now);
        Dictionary<string, object?> told = Assert.Single(Told(shooter, 0, ref at));
        Assert.Equal(arc.Guid, told[PropertyNames.NetGuid]);
        Assert.Equal(0UL, told[PropertyNames.Actor]);
        AssertNear(now, told[PropertyNames.InLocation]);
    }

    /// <summary>A hit with Tracker Rounds, from the rifle in the shooter's hands.</summary>
    internal static BulletHit TrackerHit(ScriptedPlayer shooter, BulletHitTarget target, ulong actor, Vector3D at, string bone, double now)
    {
        HitResult result = new()
        {
            BlockingHit = true,
            Location = at,
            ImpactPoint = at,
            TraceStart = at with { X = at.X - 1000 },
            TraceEnd = at with { X = at.X + 1000 },
            BoneName = new NetworkName(bone, 0),
        };
        FirearmDefinition gun = TestGameData.Items.Firearms[checked((ushort)TestGameData.Items.FerroI.UsableIndex)];
        WeaponModifiers tracker = new(
            new Dictionary<WeaponStat, WeaponStatModifier> { [WeaponStat.TaggingTime] = new(Add: TaggingSeconds, AddMultiply: 1, Multiply: 1) },
            FiringMode: null,
            BlocksSprint: null,
            AiNoise: 0);
        FirearmStats stats = FirearmStats.Of(gun with { Upgrades = [.. gun.Upgrades, tracker] }, 0, []);
        BulletHit hit = new BulletHit(shooter.Member.Id, FunctionNames.ServerHandleClientHitOnPawn, 1, target, actor, null, result, 19000, at, now).FromHand(shooter.Raid);
        return hit with { Shot = new FiredShot(1, hit.Shot!.Firearm, stats, stats.Damage, hit.Shot.Gun) };
    }

    // The marks the shooter's client is told of; it has to know the component they are on first.
    private static void ShowComponent(ScriptedPlayer shooter, ref double at)
    {
        shooter.Service(at += 0.1);
        shooter.AcknowledgeSent();
    }

    private static List<Dictionary<string, object?>> Told(ScriptedPlayer shooter, ulong actor, ref double at)
    {
        shooter.Service(at += 0.1);
        return [.. shooter.Sent.Where(bunch => bunch.Sequence is not null).SelectMany(bunch => Calls(shooter, bunch, actor))];
    }

    private static List<Dictionary<string, object?>> Calls(ScriptedPlayer player, ChannelBunch bunch, ulong actor)
    {
        if (bunch is not { Channel: ChannelLayout.Pawn, Opened: false, PackageExports: false })
        {
            return [];
        }

        BitReader start = new(bunch.Payload, bunch.PayloadBits);
        _ = start.ReadBit();
        if (start.ReadBit() || NetGuid.Read(start) != player.Player.Tagging)
        {
            return [];
        }

        Dictionary<ulong, string> known = actor == 0 ? [] : new Dictionary<ulong, string> { [actor] = ClassPaths.Actor };
        RpcCodec codec = new(new ValueCodec(GameReplication.Catalog, [], known));
        ActorContentBlock content = StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Content;
        (string function, Dictionary<string, object?> parameters) = codec.ReadCall(ClassPaths.TaggingComponent, content, RpcDirection.Client);
        return function == FunctionNames.ClientAddTag ? [parameters] : [];
    }

    private static void AssertNear(Vector3D expected, object? told)
    {
        Vector3D place = Assert.IsType<Vector3D>(told);
        Assert.Equal(expected.X, place.X, 0.1);
        Assert.Equal(expected.Y, place.Y, 0.1);
        Assert.Equal(expected.Z, place.Z, 0.1);
    }

    // How often a watcher was told that these tags of a raider changed, and nothing else.
    private static int TagChanges(ScriptedPlayer watcher, ScriptedPlayer raider, NetGameplayTag[] removed, NetGameplayTag[] added)
    {
        BitWriter writer = new();
        raider.Raid.State.TagCountChange(raider.Player, removed, added).Write(writer);
        byte[] expected = writer.ToArray();
        return watcher.Sent.Count(bunch => !bunch.PackageExports && bunch.PayloadBits == writer.Length && bunch.Payload.AsSpan(0, expected.Length).SequenceEqual(expected));
    }
}
