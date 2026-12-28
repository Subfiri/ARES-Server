using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The lightning of a map condition in a raid: what clients are sent of it and what its strikes do.</summary>
public sealed class RoundLightningTests
{
    private const string StormCondition = "ElectromagneticStorm";
    private const double Damage = 20;

    // A bolt every second, right at whoever is up, two seconds after it shows. A lone player's square and the four next to it all get their storm.
    private static readonly LightningStorm s_direct = new(new LightningImpact("Effect", [new ArcAttackDamage(ArcDamageType.Shock, Damage)], new BlastArea("Area", 300, [], false)))
    {
        WarningSeconds = 2,
        StrikeSpreadSeconds = 0,
        StormEverySeconds = 0.5,
        BoltEverySeconds = new NumberRange(1, 1),
        StormOffset = 0,
        MostStorms = 5,
        FewestStrikes = 0,
        MostStrikes = 0,
        PlayerChance = 100,
        ArcChance = 0,
        SafeSeconds = 0,
        WideSeconds = 0,
        StandingMiss = new NumberRange(0, 0),
    };

    [Fact]
    public void A_raid_without_the_condition_has_no_lightning()
    {
        ScriptedPlayer session = new();
        Assert.Null(session.Raid.Lightning);
        Assert.Null(session.Raid.State.LightningActor);
    }

    [Fact]
    public void Clients_get_the_storm_actor_and_then_each_bolt_before_it_strikes()
    {
        ScriptedPlayer session = Start(s_direct, out double at);
        (int channel, ulong guid) = session.Raid.State.LightningActor!.Value;
        Assert.Single(session.Sent, bunch => bunch.Channel == channel && bunch.Opened);
        Assert.Contains(session.Raid.SpawnedActors, actor => actor.Guid == guid);

        LightningStorms storms = session.Raid.Lightning!.Storms;
        for (int step = 0; storms.Bolts.Count == 0; step++)
        {
            Assert.True(step < 200);
            session.Service(at += 0.05);
        }

        LightningBolt bolt = Assert.Single(storms.Bolts);
        ChannelBunch expected = Bunches.Actor(channel, session.Raid.State.LightningContent(bolt));
        Assert.Single(session.Sent, bunch => bunch.Channel == channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.SequenceEqual(expected.Payload));

        double health = Health(session);
        while (session.Raid.WorldSeconds(at) < bolt.StrikesAt - 0.1)
        {
            session.Service(at += 0.05);
        }

        Assert.Equal(health, Health(session));
        session.Service(at + 0.2);
        Assert.True(Health(session) < health);
    }

    [Fact]
    public void A_client_reads_the_bolts_as_they_are()
    {
        ScriptedPlayer session = Start(s_direct, out _);
        LightningBolt bolt = new(7, new Vector3D(1000, 2000, 300), 65.25,
            [new LightningStrike(new Vector3D(900, 2000, 290), 3), new LightningStrike(new Vector3D(1100, 2000, 310), 0)]);
        ActorContentBlock content = session.Raid.State.LightningContent(bolt);

        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole]));
        PropertyLayout layout = new(GameReplication.Catalog, ClassPaths.ElectromagneticLightningStorm);
        object? element = Assert.Single(Assert.IsType<object?[]>(codec.Decode(layout, content, swapActorRoles: false)[PropertyNames.LightningRequestsReplicated], exactMatch: false));
        IReadOnlyDictionary<string, object?> members = element as IReadOnlyDictionary<string, object?> ?? Assert.IsType<SparseElement>(element).Members;
        Assert.Equal((bolt.Center, bolt.StrikesAt, bolt.Id), (members[PropertyNames.LightningCenter], members[PropertyNames.TimeStampServer], members[PropertyNames.UniqueId]));
        Assert.Equal([new Vector3D(-100, 0, -10), new Vector3D(100, 0, 10)], Assert.IsType<object?[]>(members[PropertyNames.RelativeHitLocations], exactMatch: false));
        Assert.Equal([3UL, 0UL], Assert.IsType<object?[]>(members[PropertyNames.ServerLightingStrikeTimestampsOffsetsInFrames], exactMatch: false));
    }

    [Fact]
    public void A_client_that_joins_a_heavy_storm_gets_every_bolt_on_its_way()
    {
        // More bolts at once than a packet holds, each with as many strikes as the game's storm has at most.
        const int FullBolt = 8;
        ScriptedPlayer session = Start(s_direct with { WarningSeconds = 5, PlayerChance = 0, FewestStrikes = FullBolt, MostStrikes = FullBolt }, out double at);
        LightningStorms storms = session.Raid.Lightning!.Storms;
        for (int step = 0; storms.Bolts.Count < 15; step++)
        {
            Assert.True(step < 400);
            session.Service(at += 0.05);
        }

        ScriptedPlayer late = new(session, 43);
        late.Possess();
        late.Settle(30, at);
        int channel = session.Raid.State.LightningActor!.Value.Channel;
        Assert.True(storms.Bolts.Count >= 10);
        Assert.All(storms.Bolts, bolt =>
        {
            Assert.Equal(FullBolt, bolt.Strikes.Count);
            ChannelBunch expected = Bunches.Actor(channel, session.Raid.State.LightningContent(bolt));
            Assert.Single(late.Sent, bunch => bunch.Channel == channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.SequenceEqual(expected.Payload));
        });
    }

    [Fact]
    public void A_strike_hurts_whom_it_hits_without_a_stun_and_leaves_the_others_alone()
    {
        ScriptedPlayer hit = Start(s_direct, out double at);
        Strike(hit, at);
        Assert.True(double.IsFinite(hit.Member.StruckAt));
        Assert.False(double.IsFinite(hit.Member.Electrification.StunnedAt));
        Assert.NotEmpty(hit.Raid.PlayerDamage.Events);
        Assert.Contains("lightning", hit.Raid.PlayerDamage.Events[0], StringComparison.Ordinal);

        // Its blast reaches 3 m and its effect 4 m: a strike 10 m away does nothing.
        ScriptedPlayer missed = Start(s_direct with { StandingMiss = new NumberRange(1000, 1000) }, out at);
        double health = Health(missed);
        Strike(missed, at);
        Assert.Equal(health, Health(missed));
        Assert.False(double.IsFinite(missed.Member.StruckAt));
    }

    [Fact]
    public void A_client_is_sent_the_lightning_effect_only_in_a_raid_that_has_it()
    {
        string expected = $"Default__{WorldState.EffectClass(LightningEffect.Definition.EffectClass).ClassName}";
        Assert.Contains(Exports(Start(s_direct, out _)), record => record.Path == expected);
        ScriptedPlayer regular = new();
        regular.Possess();
        regular.Settle(30, 100);
        Assert.DoesNotContain(Exports(regular), record => record.Path == expected);
        return;

        static StaticObjectExport[] Exports(ScriptedPlayer session) =>
        [
            .. session.Sent.Where(bunch => bunch.PackageExports)
                .SelectMany(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.OfType<StaticObjectExport>()),
        ];
    }

    [Fact]
    public void A_client_is_shown_the_lightning_effect_for_a_moment()
    {
        ScriptedPlayer session = Start(s_direct with { PlayerChance = 0 }, out double at);
        for (int step = 0; step < 10; step++)
        {
            session.Service(at = Math.Max(at + 0.1, 100 + SpawnInEffect.Seconds + (0.1 * step)));
        }

        double start = session.Raid.WorldSeconds(at);
        ulong effect = PlayerBurningTests.EffectDefault(session, LightningEffect.Definition);
        session.Sent.Clear();
        session.Member.StruckAt = start;
        session.Service(at + 0.01);

        // The spawn-in effect was added and removed before.
        ActiveEffectKeys keys = (ActiveEffectKeys.Initial.Next with { LastId = 1 }).Next;
        (StableSubobjectContent added, keys, int[] ids) = session.Raid.State.SelfEffectsAdded(session.Player, [new SelfEffect(effect, 1.2f, 0)], start, keys);
        ChannelBunch removed = Bunches.Actor(ChannelLayout.Pawn, session.Raid.State.EffectsRemoved(session.Player, ids, keys).Content.Write);
        Assert.Equal(1, PlayerBurningTests.Count(session, added));

        session.Service(at + 1.1);
        Assert.Equal(0, PlayerBurningTests.Count(session, removed));
        session.Service(at + 1.25);
        session.Service(at + 1.3);
        Assert.Equal(1, PlayerBurningTests.Count(session, removed));
    }

    [Fact]
    public void Lightning_breaks_the_arcs_it_strikes()
    {
        // Wide enough for an ARC that flies on after the bolt shows, but not for the player below it.
        LightningImpact deadly = new("Effect", [new ArcAttackDamage(ArcDamageType.Shock, 100000)], new BlastArea("Area", 1500, [], false));
        ScriptedPlayer session = Start(s_direct with { Impact = deadly, PlayerChance = 0, ArcChance = 100, ArcCooldownSeconds = 0 }, out double at);
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, spawn with { Z = spawn.Z + 2000 }, default)!;
        for (int step = 0; session.Raid.Arcs.Bodies.Any(body => body.Index == arc.Index); step++)
        {
            Assert.True(step < 1000);
            session.Service(at += 0.05);
        }

        Assert.Contains(session.Raid.Arcs.DamageEvents, entry => entry.Entry.Contains("struck by lightning", StringComparison.Ordinal));
    }

    [Fact]
    public void The_fossilized_lightning_a_strike_leaves_can_be_picked_up_for_a_while()
    {
        string fossil = TestGameData.Data.MapConditions[StormCondition].Lightning!.Fossil!;
        ushort item = Assert.Single(TestGameData.Raid.Items.Carried, carried => carried.Value.DataAsset == fossil).Key;
        ScriptedPlayer session = Start(s_direct with { PlayerChance = 0, Fossil = fossil, FossilEverySeconds = 1, FossilSeconds = 5 }, out double at);
        int before = session.Raid.Pickups.All.Count;
        for (int step = 0; session.Raid.Pickups.All.Count == before; step++)
        {
            Assert.True(step < 200);
            session.Service(at += 0.05);
        }

        WorldPickup left = session.Raid.Pickups.All[before];
        Assert.Equal((item, 1, false), (left.Item.AssetIndex, left.Item.Amount, left.Destroyed));
        for (int step = 0; step < 98; step++)
        {
            session.Service(at += 0.05);
        }

        Assert.False(session.Raid.Pickups.All[before].Destroyed);
        for (int step = 0; step < 4; step++)
        {
            session.Service(at += 0.05);
        }

        Assert.True(session.Raid.Pickups.All[before].Destroyed);
    }

    [Fact]
    public void The_fossilized_lightning_carries_its_glow_component_when_configured()
    {
        const string GlowClass = "/Game/Pioneer/MapConditions/ElectromagneticStorm/BP_FossilizedLightningGlow.BP_FossilizedLightningGlow_C";
        string fossil = TestGameData.Data.MapConditions[StormCondition].Lightning!.Fossil!;
        ScriptedPlayer withGlow = Start(s_direct with { PlayerChance = 0, Fossil = fossil, FossilGlow = GlowClass, FossilEverySeconds = 1, FossilSeconds = 30 }, out double at);
        int before = withGlow.Raid.Pickups.All.Count;
        for (int step = 0; withGlow.Raid.Pickups.All.Count == before; step++)
        {
            Assert.True(step < 200);
            withGlow.Service(at += 0.05);
        }

        WorldPickup glowing = withGlow.Raid.Pickups.All[before];
        Assert.NotNull(glowing.ComponentClass);
        Assert.Equal(glowing.Guid + 6, glowing.ExtraComponent);

        WorldPickup plain = glowing with { ComponentClass = null };
        ChannelBunch glowingBunch = withGlow.Raid.Pickups.InteractionBunch(glowing, 7);
        ChannelBunch plainBunch = withGlow.Raid.Pickups.InteractionBunch(plain, 7);
        Assert.True(glowingBunch.PayloadBits > plainBunch.PayloadBits);

        ChannelBunch export = withGlow.Raid.Pickups.ExportBunch([withGlow.Raid.Pickups.Archetype, glowing.DataAsset, glowing.ComponentClass!.Value]);
        Assert.True(export.PayloadBits > 0);

        ScriptedPlayer withoutGlow = Start(s_direct with { PlayerChance = 0, Fossil = fossil, FossilGlow = null, FossilEverySeconds = 1, FossilSeconds = 30 }, out double plainAt);
        int plainBefore = withoutGlow.Raid.Pickups.All.Count;
        for (int step = 0; withoutGlow.Raid.Pickups.All.Count == plainBefore; step++)
        {
            Assert.True(step < 200);
            withoutGlow.Service(plainAt += 0.05);
        }

        Assert.Null(withoutGlow.Raid.Pickups.All[plainBefore].ComponentClass);
    }

    // A raider who stands in a raid with the lightning, with the time of the next service.
    private static ScriptedPlayer Start(LightningStorm lightning, out double at)
    {
        ScriptedPlayer session = new(condition: TestGameData.Data.MapConditions[StormCondition] with { Lightning = lightning });
        session.Possess();
        (_, at) = session.Settle(30, 100);
        return session;
    }

    // Serves the raid until the first bolt struck.
    private static void Strike(ScriptedPlayer session, double at)
    {
        LightningStorms storms = session.Raid.Lightning!.Storms;
        double? strikesAt = null;
        for (int step = 0; strikesAt is null || session.Raid.WorldSeconds(at) <= strikesAt; step++)
        {
            Assert.True(step < 400);
            session.Service(at += 0.05);
            strikesAt ??= storms.Bolts.Count > 0 ? storms.Bolts[0].StrikesAt : null;
        }
    }

    private static double Health(ScriptedPlayer session) => session.Member.Vitals.Health + session.Member.Vitals.Shield.Health;
}
