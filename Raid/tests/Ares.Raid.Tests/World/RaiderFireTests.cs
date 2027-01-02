using System.Numerics;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Players;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The fires and the smoke that grenades, rounds and traps of raiders leave: whom they burn and hide, and what clients are sent.</summary>
public sealed class RaiderFireTests
{
    private const long Self = 42;
    private const long Other = 43;
    private const double Step = 1.0 / 30;

    private const string FireClass = "/Game/Test/BP_WItem_TestFire.BP_WItem_TestFire_C";

    // Its flames reach far, so that whoever stands in its middle is in one wherever they land.
    private static readonly GroundFireDefinition s_fire = new(FireClass, 6, 4, 400, 0.2, 100, 600, 300, GameNames.BurningEffects.Fire);

    [Fact]
    public void It_burns_its_owner_and_other_raiders_and_names_who_lit_it()
    {
        ScriptedPlayer session = Ready(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        Vector3D beside = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 3000 };
        (_, at) = other.Settle(30, at, beside);
        at += SpawnInEffect.Seconds;
        WorldFirePatch own = Light(session, session.Member.Spawn.Location, at);
        Light(session, beside, at);
        for (int step = 0; step < 15; step++)
        {
            Advance(session, at += Step);
        }

        Assert.True(own.Flames.Count > 0);
        Assert.Equal(($"player {Self} (DA_Item_Test fire)", null), Burn(session));
        Assert.Equal(($"player {Self} (DA_Item_Test fire)", Self), Burn(other));
        Assert.Equal("DA_Item_Test", Assert.Single(other.Member.Burning.Burns).Source.Shown.Item);

        for (int step = 0; step < 4 / Step; step++)
        {
            Advance(session, at += Step);
        }

        Assert.Empty(session.Raid.Arcs.Fires);
        return;

        static (string Name, long? Attacker) Burn(ScriptedPlayer player)
        {
            BurnSource source = Assert.Single(player.Member.Burning.Burns).Source;
            return (source.Name, source.Attacker);
        }
    }

    [Fact]
    public void An_arc_in_it_burns_and_turns_on_who_lit_it()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D there = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 3000 };
        WorldArc arc = arcs.Spawn(Arcs.Tick, there with { Z = there.Z + 10 }, default)!;
        WorldArc far = arcs.Spawn(Arcs.Tick, there with { X = there.X + 3000, Z = there.Z + 10 }, default)!;
        for (int step = 0; step < 10; step++)
        {
            Advance(session, at += Step);
        }

        double whole = arcs.Health(arc)!.Health.Sum();
        Light(session, arcs.Pose(arc).Location, at);
        for (int step = 0; step < 12; step++)
        {
            Advance(session, at += Step);
        }

        Assert.InRange(arcs.Health(arc)!.Health.Sum(), 0, whole - 0.1);
        Assert.Equal(whole, arcs.Health(far)!.Health.Sum());
        Assert.Equal(session.Player.AiTarget, arcs.Perception(arc).Target);
        Assert.Contains(arcs.DamageEvents, entry => entry.Entry.Contains($"burned by 0x{session.Player.Pawn:x}", StringComparison.Ordinal));
    }

    [Fact]
    public void Clients_get_it_with_its_own_class_and_who_lit_it()
    {
        ScriptedPlayer session = Ready(out double at);
        Vector3D there = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 2000 };
        WorldFirePatch fire = Light(session, there, at);
        for (int step = 0; step < 15; step++)
        {
            Advance(session, at += Step);
        }

        Assert.Equal("/Game/Test/BP_WItem_TestFire.Default__BP_WItem_TestFire_C", fire.Look.ArchetypePath);
        ChannelBunch[] sent = [.. session.Sent.Where(bunch => session.Raid.Channels.FirePatches.Contains(bunch.Channel))];
        Dictionary<string, object?> values = PlayerFirePatchTests.Opened(sent[0], ArcFirePatches.ActorClass, new Dictionary<ulong, string>
        {
            [session.Player.Pawn] = session.Raid.State.Objects([session.Player.Pawn])[session.Player.Pawn],
        });
        Assert.Equal(session.Player.Pawn, values[PropertyNames.Instigator]);
        Assert.Equal(1 + fire.Flames.Count, sent.Length);
    }

    [Fact]
    public void Each_kind_of_fire_has_ids_of_its_own_and_a_dead_arcs_fire_keeps_its()
    {
        ArcFireLook first = ArcFireLook.Of(s_fire, 0);
        ArcFireLook second = ArcFireLook.Of(s_fire with { FireClass = "/Game/Test/B.B_C" }, 1);
        Assert.Equal(4, new HashSet<ulong> { first.PackageGuid, first.Archetype, second.PackageGuid, second.Archetype }.Count);
        Assert.Same(ArcFireLook.Patch, ArcFireLook.Of(ArcFirePatches.Kind, 3));
    }

    /// <summary>What an item leaves is known by its class alone, so every item that leaves something goes the same way.</summary>
    [RealDataFact]
    public void What_an_item_leaves_is_a_cloud_or_a_fire_by_its_class()
    {
        ScriptedPlayer session = Ready(out double at);
        RaidWorld raid = session.Raid;
        Vector3D there = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 2000 };
        RoundShooter owner = Owner(session);
        double world = raid.WorldSeconds(at);
        Assert.False(raid.Leave(null, there, owner, "DA_Item_Test", world));
        Assert.False(raid.Leave("/Game/Test/Nothing.Nothing_C", there, owner, "DA_Item_Test", world));
        Assert.True(raid.Leave(GameNames.GasClouds.SmokeGrenade, there, owner, "DA_Item_Test", world));
        Assert.Equal(new SmokeBall(there, 350), Assert.Single(raid.Gas.Smoke));

        Assert.SkipWhen(TestGameData.Data.Items.GroundFiresByClass.Count == 0, "The game data was extracted before it held the fires on the ground.");
        Assert.All(TestGameData.Data.Items.GroundFiresByClass, fire =>
        {
            Assert.True(raid.Leave(fire.Key, there, owner, "DA_Item_Test", world));
            Assert.Equal(fire.Value, Assert.IsType<WorldFirePatch>(raid.Arcs.Fires[^1]).Definition);
        });
    }

    [Fact]
    public void Nothing_sees_into_or_through_smoke()
    {
        List<SmokeBall> smoke = [];
        SightLines sight = new(null, null, () => smoke);
        Vector3D eye = new(0, 0, 100);
        Vector3D target = new(2000, 0, 100);
        Assert.Equal(1, sight.Clearness(eye, target, 0));

        smoke.Add(new SmokeBall(new Vector3D(1000, 300, 100), 350));
        Assert.Equal(0, sight.Clearness(eye, target, 0));
        Assert.Equal(0, sight.Clearness(eye, new Vector3D(1000, 300, 100), 0));
        Assert.Equal(0, sight.Clearness(new Vector3D(1000, 300, 100), eye, 0));

        // Beside it, before it and behind it.
        Assert.Equal(1, sight.Clearness(eye, target with { Y = -600 }, 0));
        Assert.Equal(1, sight.Clearness(eye, new Vector3D(700, 0, 100), 0));
        Assert.Equal(1, sight.Clearness(new Vector3D(1300, 0, 100), target, 0));
    }

    [Fact]
    public void Smoke_hides_as_long_as_it_stays_and_doses_nobody()
    {
        List<RaidGasCloud> dosed = [];
        WorldGasClouds clouds = new(dosed.Add);
        clouds.Spread(GasClouds.GasGrenade, default, 0);
        clouds.Spread(GasClouds.SmallSmokeGrenade, new Vector3D(500, 0, 0), 0);
        clouds.Advance(5.9);
        Assert.Equal(new SmokeBall(new Vector3D(500, 0, 0), 250), Assert.Single(clouds.Smoke));
        Assert.Equal(GasClouds.GasGrenade, Assert.Single(dosed).Kind);

        clouds.Advance(6);
        Assert.Empty(clouds.Smoke);
        Assert.Single(clouds.Live);
    }

    private static RoundShooter Owner(ScriptedPlayer session) =>
        new(Self, checked((uint)session.Player.Pawn), session.Player.AiTarget, session.Member.Spawn.Location, false);

    private static WorldFirePatch Light(ScriptedPlayer session, Vector3D place, double at) =>
        session.Raid.Arcs.StartFire(s_fire, ArcFireLook.Of(s_fire, 0), place with { Z = place.Z + 10 }, new FireStarter(Owner(session), "DA_Item_Test"), at)!;

    private static void Advance(ScriptedPlayer session, double at)
    {
        session.Raid.Arcs.Advance(at);
        session.Service(at);
    }

    private static ScriptedPlayer Ready(out double at) => OnFloor(null, out at);

    /// <summary>A client on a large floor, once nothing protects it after its spawn any more.</summary>
    /// <param name="party">Who is in the first squad; null for the client alone.</param>
    /// <param name="at">The clock then.</param>
    /// <param name="loadout">What the client brings; null for nothing.</param>
    /// <returns>The client.</returns>
    internal static ScriptedPlayer OnFloor(IReadOnlyList<long>? party, out double at, PlayerLoadout? loadout = null)
    {
        Vector3D feet = new ScriptedPlayer().Member.Spawn.Location;
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex }),
            builder.AddCell("/Game/Cell", []), SyntheticMaps.At(feet.X, feet.Y, feet.Z - 10),
            CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile)
                | CollisionChannelMask.Of(ArcWeaponDefaults.BulletTraceChannel));
        ScriptedPlayer session = new(collision: builder.Build(), party: party, loadout: loadout);
        session.Possess();
        (_, at) = session.Settle(30, 100);
        at += SpawnInEffect.Seconds;
        session.Sent.Clear();
        return session;
    }
}
