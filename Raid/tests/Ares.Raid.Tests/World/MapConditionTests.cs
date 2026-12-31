using Ares.Common.Game.Players;
using Ares.Common.Game.Raids;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests.World;

/// <summary>Raids under a map condition, which run by its round configuration instead of the map's regular one.</summary>
public sealed class MapConditionTests
{
    private const string NightRaid = "NightRaid";

    // Every party has a start of its own; Riven Tides has the fewest in a regular raid.
    private const int FullRaidStarts = 15;

    /// <summary>The extracted maps; one empty name, which every test skips, without real game data.</summary>
    public static TheoryData<string> Maps => MapRaidTests.Maps;

    [Theory]
    [MemberData(nameof(Maps))]
    public void A_night_raid_is_dark_has_two_ways_out_and_no_hatch(string name)
    {
        RaidGameData data = Load(name);
        RoundConfiguration condition = data.Data.MapConditions[NightRaid];
        RaidWorld raid = new ScriptedPlayer(gameData: data, condition: condition).Raid;

        Assert.Contains(raid.Lighting, data.Map.RoundLightingGroups[condition.LightingGroup!].Select(choice => choice.Tag));
        Assert.Equal(2, WaysOut(raid));
        Assert.All(raid.Hatches.Hatches, hatch => Assert.Equal(ExtractionState.Disabled, raid.HatchStates.Get(hatch.Index).State));
        Assert.Equal(condition.AssetId, raid.State.GameState.Properties[PropertyNames.MapConditionId]);
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void A_regular_raid_announces_no_condition_and_has_every_way_out(string name)
    {
        RaidGameData data = Load(name);
        RaidWorld raid = new ScriptedPlayer(gameData: data).Raid;

        Assert.Equal(data.Map.ExtractionPoints.Length + data.Map.MultiProbes.Length, WaysOut(raid));
        Assert.All(raid.Hatches.Hatches, hatch => Assert.Equal(ExtractionState.Closed, raid.HatchStates.Get(hatch.Index).State));
        Assert.DoesNotContain(PropertyNames.MapConditionId, raid.State.GameState.Properties.Keys);
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_condition_a_map_offers_runs_by_its_own_rules_there(string name)
    {
        RaidGameData data = Load(name);
        MapConditionRotations rotations = ShippedContent.Value.MapConditions.Maps[data.Data.RaidMaps.Single(map => map.World == name).Scenario];
        List<string> problems = [];
        foreach (string key in rotations.Names)
        {
            RoundConfiguration condition = data.Data.MapConditions[key];
            RaidWorld raid = new ScriptedPlayer(gameData: data, condition: condition).Raid;
            Check(Equals(raid.State.GameState.Properties[PropertyNames.MapConditionId], condition.AssetId), "is not announced");
            Check(raid.Timer.Length.Equals(condition.MaxSessionLength), "has another length");

            // The map's own choices for the condition, however it spells the group; without any, those of a regular raid.
            string[] lightings = [.. data.Map.RoundLightingGroups.Where(group => string.Equals(group.Key, condition.LightingGroup, StringComparison.OrdinalIgnoreCase))
                .SelectMany(group => group.Value).Select(choice => choice.Tag)];
            Check((lightings.Length > 0 ? lightings : data.Map.RaidLightings.Select(row => row.Tag)).Contains(raid.Lighting), $"has the lighting {raid.Lighting}");
            Check(!Layers(data, condition.DataLayers).Except(raid.ActiveDataLayers).Any(), "lacks a data layer");
            Check(!raid.ActiveDataLayers.Intersect(Layers(data, condition.ExcludedDataLayers ?? [])).Any(), "has a data layer it excludes");
            Check(Spawns.Eligible(data.Map, condition, raid.ActiveDataLayers).Count >= FullRaidStarts, "has too few player starts");
            Check(raid.Population.PickedSpawners > 0, "has no ARC spawner");
            Check(raid.Loot.Containers.Count > 0, "has no loot");
            continue;

            void Check(bool holds, string problem)
            {
                if (!holds)
                {
                    problems.Add($"{key} {problem}");
                }
            }
        }

        Assert.Empty(problems);
    }

    [RealDataTheory]
    [InlineData(Structs.Game.GameNames.Maps.Dam)]
    [InlineData(Structs.Game.GameNames.Maps.Spaceport)]
    [InlineData(Structs.Game.GameNames.Maps.BlueGate)]
    public void The_Queen_and_the_Matriarch_come_only_to_the_raids_of_their_condition(string name)
    {
        RaidGameData data = Load(name);
        for (int seed = 0; seed < 50; seed++)
        {
            Assert.Equal((1, 0), Giants(data.Data.MapConditions["Harvester"], seed));
            Assert.Equal((0, 1), Giants(data.Data.MapConditions["Spearmint"], seed));
            Assert.Equal((0, 0), Giants(data.Map.Rounds[0], seed));
        }

        return;

        (int Queens, int Matriarchs) Giants(RoundConfiguration round, int seed)
        {
            string[] picks = [.. ArcSpawnSelection.Pick(data.Map.ArcSpawnNodes, round.ContentQuery, new Random(seed)).Select(pick => pick.Spawner)];
            return (Count(Arcs.Queen), Count(Arcs.Matriarch));

            int Count(ArcClass type) => data.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(type.EnemyType)).Sum(spawner => picks.Count(pick => pick == spawner.Id));
        }
    }

    [RealDataTheory]
    [InlineData(Structs.Game.GameNames.Maps.Dam, "Harvester", "queen")]
    [InlineData(Structs.Game.GameNames.Maps.Spaceport, "Harvester", "queen")]
    [InlineData(Structs.Game.GameNames.Maps.BlueGate, "Harvester", "queen")]
    [InlineData(Structs.Game.GameNames.Maps.Dam, "Spearmint", "matriarch")]
    [InlineData(Structs.Game.GameNames.Maps.Spaceport, "Spearmint", "matriarch")]
    [InlineData(Structs.Game.GameNames.Maps.BlueGate, "Spearmint", "matriarch")]
    public void One_giant_lives_in_a_raid_of_its_condition_once_players_come_near(string name, string condition, string giant)
    {
        const double Away = 9000;
        const double Seconds = 20;
        RaidGameData data = Load(name);
        ArcClass type = Arcs.Find(giant)!;
        WorldArcs arcs = new ArcYard { Game = data, Ways = data.GroundPaths() }.Build();
        ArcPopulation population = new(data.ArcPopulation, data.Data.MapConditions[condition].ContentQuery, 1, arcs, null, (_, _) => false);
        ArcSpawnObserver[] players = [.. data.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(type.EnemyType))
            .Select(spawner => new ArcSpawnObserver(spawner.Location with { X = spawner.Location.X + Away }, default))];

        for (double now = 1000; now < 1000 + Seconds; now += 1.0 / 30)
        {
            population.Advance(now, null, null, players);
        }

        WorldArc living = Assert.Single(arcs.All, arc => arc.Class == type && !arc.Destroyed && !arcs.IsWreck(arc));
        Vector3D start = arcs.Pose(living).Location;
        Assert.All(players, player => Assert.True(ArcRoutes.Distance(start, player.Location) >= 4000, "it started too near to a player"));
    }

    /// <summary>
    /// The conditions that bring no ARC spawners or no loot of their own, map by map: the content map claims neither for them.
    /// Those with less loot than a regular raid leave out groups of it.
    /// </summary>
    public static TheoryData<string, string[], string[], string[]> WithoutOwnContent => new()
    {
        // Map, conditions with the ARCs of a regular raid, with its loot, and with less loot.
        { Structs.Game.GameNames.Maps.Dam, ["HarvestSeason", "ProbeHeist"], ["Harvester", "NightRaid", "ProbeHeist", "Spearmint", "WindStorm"], ["ElectromagneticStorm"] },
        { Structs.Game.GameNames.Maps.BuriedCity, ["Frostbite", "HarvestSeason", "ProbeHeist"], ["BirdCity", "NightRaid", "ProbeHeist", "WindStorm"], [] },
        {
            Structs.Game.GameNames.Maps.Spaceport, ["Frostbite", "HarvestSeason", "ProbeHeist"],
            ["ElectromagneticStorm", "Harvester", "NightRaid", "ProbeHeist", "Spearmint", "WindStorm"], ["Frigate"]
        },
        {
            Structs.Game.GameNames.Maps.BlueGate, ["Frostbite", "HarvestSeason", "ProbeHeist"],
            ["ElectromagneticStorm", "Harvester", "Spearmint", "WindStorm"], ["Frigate", "NightRaid", "ProbeHeist"]
        },
        { Structs.Game.GameNames.Maps.StellaMontis, [], ["NightRaid"], [] },
        { Structs.Game.GameNames.Maps.RivenTides, ["BuriedTreasure", "Frostbite", "HarvestSeason", "ProbeHeist"], ["BuriedTreasure", "NightRaid", "ProbeHeist"], [] },
        { Structs.Game.GameNames.Maps.PendolaPass, [], ["Ceasefire", "NightRaid", "Redirection"], [] },
    };

    [RealDataTheory]
    [MemberData(nameof(WithoutOwnContent))]
    public void The_conditions_without_their_own_ARCs_or_loot_are_known(string name, string[] regularArcs, string[] regularLoot, string[] lessLoot)
    {
        RaidGameData data = Load(name);
        MapConditionRotations rotations = ShippedContent.Value.MapConditions.Maps[data.Data.RaidMaps.Single(map => map.World == name).Scenario];
        RoundConfiguration regular = data.Map.Rounds[0];
        RoundConfiguration[] conditions =
        [
            .. rotations.Names.Order(StringComparer.Ordinal).Select(key => data.Data.MapConditions[key]),
        ];
        int[] regularGroups = Groups(regular);
        RoundConfiguration[] ownLoot = [.. conditions.Where(condition => Groups(condition).Except(regularGroups).Any() || OwnLayersHoldLoot(condition))];

        // What a raid may pick from, not what one seed picks: a condition's activity without spawners uses up random numbers too.
        HashSet<string> regularSpawners = Spawners(regular);
        Assert.Equal(regularArcs, conditions.Where(condition => Spawners(condition).SetEquals(regularSpawners)).Select(condition => condition.Key));
        Assert.Equal(regularLoot, conditions.Except(ownLoot).Where(condition => Groups(condition).SequenceEqual(regularGroups)).Select(condition => condition.Key));
        Assert.Equal(lessLoot, conditions.Except(ownLoot).Where(condition => !Groups(condition).SequenceEqual(regularGroups)).Select(condition => condition.Key));
        return;

        // The spawners of every activity a round can reach from the roots of the tree.
        HashSet<string> Spawners(RoundConfiguration round)
        {
            IReadOnlyList<ArcSpawnNode> nodes = data.Map.ArcSpawnNodes;
            HashSet<int> reached = [];
            Queue<int> open = new(Enumerable.Range(0, nodes.Count).Except(nodes.SelectMany(node => node.Subnodes)));
            while (open.TryDequeue(out int index))
            {
                if (!reached.Add(index))
                {
                    continue;
                }

                foreach (int child in nodes[index].Subnodes.Where(child => nodes[child].ContentTags.Count == 0 || round.ContentQuery.Matches(nodes[child].ContentTags)))
                {
                    open.Enqueue(child);
                }
            }

            return [.. reached.SelectMany(index => nodes[index].Containers).SelectMany(container => container.Spawners)];
        }

        int[] Groups(RoundConfiguration round) =>
            [.. Enumerable.Range(0, data.Map.DynamicLootGroups.Length).Where(index => DynamicLootRuns.InRound(data.Map.DynamicLootGroups[index].Rounds, round.ContentQuery))];

        bool OwnLayersHoldLoot(RoundConfiguration condition)
        {
            string[] own = Layers(data, condition.DataLayers.Except(regular.DataLayers));
            return data.Map.LootSockets.Select(socket => socket.DataLayer).Concat(data.Map.LooseItemSockets.Select(socket => socket.DataLayer))
                .Concat(data.Map.PlacedLoot.Select(container => container.DataLayer)).Concat(data.Map.DynamicLootSpawners.Select(spawner => spawner.DataLayer))
                .Concat(data.Map.Husks?.Placed.Select(husk => husk.DataLayer) ?? [])
                .Any(layer => own.Contains(layer));
        }
    }

    [RealDataFact]
    public void A_condition_adds_its_data_layers_and_keeps_out_those_it_excludes()
    {
        // The Locked Gate condition swaps the regular gate of Blue Gate for its own.
        RaidGameData data = Load(Structs.Game.GameNames.Maps.BlueGate);
        RoundConfiguration condition = data.Data.MapConditions["LockedGate"];
        string[] own = Layers(data, condition.DataLayers.Except(data.Map.Rounds[0].DataLayers));
        string[] excluded = Layers(data, condition.ExcludedDataLayers!);

        IReadOnlyList<string> regular = new ScriptedPlayer(gameData: data).Raid.ActiveDataLayers;
        IReadOnlyList<string> under = new ScriptedPlayer(gameData: data, condition: condition).Raid.ActiveDataLayers;

        Assert.NotEmpty(own);
        Assert.NotEmpty(excluded);
        Assert.Empty(regular.Intersect(own));
        Assert.Empty(excluded.Except(regular));
        Assert.Empty(own.Except(under));
        Assert.Empty(under.Intersect(excluded));
    }

    [RealDataFact]
    public void A_forced_lighting_gives_way_to_a_condition_that_has_its_own()
    {
        RaidGameData data = Load(Structs.Game.GameNames.Maps.Dam);
        RoundConfiguration night = data.Data.MapConditions[NightRaid];
        RoundConfiguration husks = data.Data.MapConditions["HuskusPocus"];
        string[] dark = [.. data.Map.LightingsOf(night).Select(choice => choice.Tag)];
        string forced = data.Map.RaidLightings.First(row => !dark.Contains(row.Tag)).Tag;

        Assert.Contains(Lighting(night), dark);
        Assert.Equal(forced, Lighting(husks));
        Assert.Equal(forced, Lighting(null));
        return;

        string Lighting(RoundConfiguration? condition)
        {
            RaidWorlds worlds = new(data, () => 0, forced, () => 1, condition: condition);
            worlds.Prepare(Guid.NewGuid().ToString(), [1]);
            return worlds.Current!.Lighting!;
        }
    }

    [Fact]
    public void Players_who_may_not_hurt_others_still_hurt_themselves_and_so_does_the_environment()
    {
        ScriptedPlayer victim = new();
        RaidPlayer member = victim.Member;
        PlayerDamageLog log = new(victim.Raid.Experience, (attacker, hurt) => attacker == hurt.Id);
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.Blunt, 25)], ArmorZone.Body);
        PlayerHitSource shown = new(0, null, null, new Vector3D(0, 0, 0), new Vector3D(0, 0, 0), new Vector3D(0, 0, 0), default);

        PlayerDamageOutcome blocked = log.Apply(member, hit, "player 99", shown, attacker: member.Id + 1);
        Assert.Equal(0, blocked.RawDamage);
        Assert.True(member.Vitals.IsFullHealth);
        Assert.Equal(0, member.Hits.End);
        Assert.Empty(log.Events);

        PlayerDamageOutcome self = log.Apply(member, hit, "self", shown, attacker: member.Id);
        Assert.Equal(25, self.RawDamage);
        Assert.False(member.Vitals.IsFullHealth);
        Assert.Single(log.Events);

        PlayerDamageOutcome environment = log.Apply(member, hit, "ARC", shown, attacker: null);
        Assert.Equal(25, environment.RawDamage);
        Assert.Equal(2, log.Events.Count);
    }

    [Fact]
    public void Zero_damage_player_hit_preserves_zone_and_zero_part_amount()
    {
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.Blunt, 0)], ArmorZone.Body);
        PlayerDamagePart part = Assert.Single(hit.Damage);

        Assert.Equal(ArmorZone.Body, hit.Zone);
        Assert.Equal(ArcDamageType.Blunt, part.Type);
        Assert.Equal(0, part.Amount);
    }

    [RealDataFact]
    public void A_ceasefire_raid_ignores_player_bullets()
    {
        RaidGameData data = Load(Structs.Game.GameNames.Maps.Dam);
        RoundConfiguration ceasefire = data.Data.MapConditions["Ceasefire"];
        RoundConfiguration night = data.Data.MapConditions[NightRaid];
        Assert.False(new ScriptedPlayer(gameData: data, condition: night).Raid.Ceasefire);

        ScriptedPlayer shooter = new(gameData: data, loadout: WeaponTests.WithWeapons(), condition: ceasefire);
        shooter.Possess();
        ScriptedPlayer victim = new(shooter, shooter.Member.Id + 1);
        victim.Possess();
        Assert.True(victim.Raid.Ceasefire);

        Vector3D at = victim.Member.Spawn.Location;
        HitResult result = new()
        {
            BlockingHit = true,
            Location = at,
            ImpactPoint = at,
            TraceStart = at with { X = at.X - 300 },
            TraceEnd = at with { X = at.X + 1000 },
            BoneName = new NetworkName("spine_03", 0),
        };
        BulletHit shot = new BulletHit(shooter.Member.Id, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.Player, victim.Player.Pawn, null, result, 19000, at, 0, victim.Member.Id)
            .FromHand(victim.Raid);

        PlayerDamageOutcome outcome = victim.Raid.ApplyPlayerBullet(shot)!;
        Assert.Equal(0, outcome.RawDamage);
        Assert.True(victim.Member.Vitals.IsFullHealth);
        Assert.Equal(0, victim.Member.Hits.End);
        Assert.Empty(victim.Raid.PlayerDamage.Events);
    }

    // Names of the map's data layers among those of a round.
    private static string[] Layers(RaidGameData data, IEnumerable<RoundDataLayer> layers)
    {
        HashSet<string> packages = [.. layers.Select(layer => layer.Package)];
        return [.. data.Map.DataLayers.Where(layer => packages.Contains(layer.Asset[..layer.Asset.LastIndexOf('.')])).Select(layer => layer.Name)];
    }

    // The extraction points and MultiProbe points that are not shut down.
    private static int WaysOut(RaidWorld raid) =>
        raid.Extraction.Points.Count(point => raid.ExtractionStates.Get(point.Index).State != ExtractionState.Disabled)
        + Enumerable.Range(0, raid.MultiProbeStates.Count).Count(point => raid.MultiProbeStates.Get(point).State != ExtractionState.Disabled);

    private static RaidGameData Load(string name) => RealMaps.Game(name);
}
