using Ares.Common.Game.Quests;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Quests;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.Quests;

/// <summary>The quests ARES ships, as raids count them.</summary>
public sealed class ShippedQuestTests
{
    private const long Player = 42;

    // The goals that ask for something no raid has yet.
    private static readonly int[] s_missing =
    [
        246833053, // The Trifecta: destroy a Firefly's fuel tank
        287050823, // What Goes Around: destroy an ARC with a Fireball Burner
        302356188, // High-Voltage Exposure: destroy ARC Turbines
        354062823, // Compact Combustion Charges: deal damage with Blaze Grenades
        429335775, // Disrupting the Frigate: loot its cargo
        514323988, // Beam Resonance Tech: damage Vaporizers
        514589778, // Boarding the Frigate: damage a Hydra
        557838337, // Disrupting the Frigate: destroy Vaporizers
        562853337, // A Prime Specimen: use a Deforester
        679863162, // A Prime Specimen: loot a Deforester
        706797699, // Disrupting the Frigate: destroy its Power Cores
        726475207, // Boarding the Frigate: damage a Vaporizer
        734565768, // Disrupting the Frigate: destroy Hydras
        826225862, // Sparks Fly: destroy an ARC with a sticky grenade
        864787274, // Disrupting the Frigate: open its cargo
        912001812, // A Better Use: loot a Supply Drop
        991756828, // A Better Use: call a Supply Drop
    ];

    // The Trials that ask for something no raid has yet: gadgets that are not thrown or placed, ARCs without a turbine, and objects to search.
    private static readonly int[] s_missingTrials =
    [
        119910510, // Loot ARC enemies
        141256458, // Damage ARC Turbines
        146257697, // Damage ARC using a Blaze Grenade
        162092216, // Search Raider Caches
        245961485, // Damage flying ARC using Fireworks
        280984905, // Loot ARC enemies
        316800189, // Damage ARC using Wolfpack
        319235079, // Search Raider Caches
        334497027, // Disarm mines during Locked Gate
        350916637, // Loot ARC enemies
        378899813, // Damage ARC using a Blaze Grenade
        417947867, // Search Raider Caches
        427273022, // Damage ARC enemies using the Deadline
        466323163, // Damage ARC using a single Trailblazer
        489945682, // Deal damage using a Bully Fragmenter
        496462694, // Damage Vaporizers
        503439121, // Search Supply Drops
        504630503, // Search Supply Drops
        524287842, // Search Supply Drops
        550430102, // Damage Vaporizers
        572760761, // Destroy multiple ARC enemies with a Wolfpack
        603373793, // Deal as much damage as possible using a Blaze Grenade
        637091121, // Damage ARC enemies using Pop Triggers
        648405770, // Search Supply Drops
        648445136, // Damage ARC using a single Deadline
        667934268, // Damage ARC enemies using Fireball Burners
        669586301, // Search Supply Drops
        684422020, // Deal Damage using Skulker Targeter
        694603068, // Search Supply Drops
        737927377, // Search frozen Raider Caches
        752501754, // Damage ARC Turbines
        766623908, // Destroy Vaporizers
        782488689, // Search destroyed ARC
        850262204, // Deal damage using single Bully Fragmenter
        865965529, // Search Raider Caches
        886543531, // Damage Flying ARC using Snap Blast
        891222774, // Search Supply Drops
        904929439, // Search frozen Raider Caches
        920653186, // Damage ARC Turbines
        996505250, // Damage ARC enemies using a Deadline
    ];

    private static IReadOnlyList<QuestDefinition> Quests => ShippedContent.Value.Quests;

    private static IEnumerable<QuestGoal> Goals => Quests.SelectMany(quest => quest.Goals.Values).Where(goal => goal.Kind == QuestGoalKind.Atomic);

    [Fact]
    public void A_raid_counts_every_goal()
    {
        PlayerQuests player = PlayerQuests.Of(Quests.ToDictionary(quest => quest.Id), [.. Quests.Select(quest => new AcceptedQuest(quest.Id, []))], static _ => 0, map: null);
        RaidQuests raid = new(new QuestPlaces([]));
        raid.Join(new QuestMember(Player, [Player], player));

        Assert.Equal(Goals.Select(goal => goal.Id).Order(), player.Goals.Select(goal => goal.Goal.Id).Order());
        Assert.All(player.Trees, tree => Assert.Contains(tree.Goals, goal => goal.Open || goal.Goal.NotCounted));
        Assert.All(player.Goals, goal => Assert.NotEqual(RaidGoalKind.None, goal.Goal.Kind));
        Assert.All(player.Goals.Where(goal => goal.Open), goal => Assert.True(raid.Listens(goal.Goal.Kind)));
    }

    [RealDataFact]
    public void Every_goal_a_raid_counts_can_be_reached_on_a_map_but_those_known_to_be_missing()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.QuestTargets.ById.Count == 0 || data.LeftOutMaps.Length > 0, "The game data has no quest targets, or not every map.");
        Reach[] maps = [.. data.Maps.Select(map => new Reach(data, map))];

        Assert.Equal(s_missing, Goals.Where(goal => !maps.Any(map => map.Reaches(goal))).Select(goal => goal.Id).Order());
    }

    /// <summary>When this fails for a feat, <c>content/feats.json</c> marks its goal as <c>notCounted</c> although raids count it, or lacks the mark: players would get a feat nobody can do.</summary>
    [RealDataFact]
    public void Every_feat_players_get_can_be_done_on_a_map()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.QuestTargets.ById.Count == 0 || data.LeftOutMaps.Length > 0, "The game data has no quest targets, or not every map.");
        Reach[] maps = [.. data.Maps.Select(map => new Reach(data, map))];
        QuestGoal[] goals = [.. ShippedContent.Value.Feats.All.Select(feat => feat.Root)];

        Assert.Equal(goals.Where(goal => goal.NotCounted).Select(goal => goal.Id), goals.Where(goal => !maps.Any(map => map.Reaches(goal))).Select(goal => goal.Id));
    }

    /// <summary>When this fails for a goal raids count now, take its mark off in <c>content/projects.json</c>.</summary>
    [RealDataFact]
    public void Every_quest_of_a_project_can_be_done_on_a_map()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.QuestTargets.ById.Count == 0 || data.LeftOutMaps.Length > 0, "The game data has no quest targets, or not every map.");
        Reach[] maps = [.. data.Maps.Select(map => new Reach(data, map))];
        IReadOnlyList<QuestDefinition> quests = ShippedContent.Value.Projects.Quests;
        Assert.Equal([], quests.SelectMany(quest => quest.Goals.Values).Where(goal => goal.Action is not null && !maps.Any(map => map.Reaches(goal))).Select(goal => goal.Id).Order());
        Assert.All(quests, quest => Assert.True(quest.Root.IsDone(goal => quest.Goals[goal].Action?.Amount ?? 0), quest.Description.Title));
    }

    /// <summary>When this fails for a Trial raids count now, take it off the list.</summary>
    [RealDataFact]
    public void Every_Trial_can_be_done_on_a_map_but_those_known_to_be_missing()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.QuestTargets.ById.Count == 0 || data.LeftOutMaps.Length > 0, "The game data has no quest targets, or not every map.");
        Reach[] maps = [.. data.Maps.Select(map => new Reach(data, map))];

        Assert.Equal(s_missingTrials, ShippedContent.Value.Trials.Goals.Where(goal => !maps.Any(map => map.Reaches(goal.Root))).Select(goal => goal.Id).Order());
    }

    [Fact]
    public void Party_Like_Ferrovia_is_done_with_the_tenth_snowball()
    {
        const long Snowball = 1958396827;
        QuestDefinition party = ShippedContent.Value.Projects.Quests.Single(quest => quest.Goals.ContainsKey(493656975));
        PlayerQuests player = PlayerQuests.Of(new Dictionary<int, QuestDefinition> { [party.Id] = party }, [new AcceptedQuest(party.Id, [])], static _ => 0, map: null);
        RaidQuests raid = new(new QuestPlaces([]));
        raid.Join(new QuestMember(Player, [Player], player));
        for (ulong hit = 1; hit <= 9; hit++)
        {
            raid.Hit(Player, new QuestArc(hit, static number => number == QuestTargets.Anything, default, static number => number == Snowball));
        }

        raid.Hit(Player, new QuestRaider(Player + 1, default, static number => number == QuestTargets.Anything));
        Assert.True(player.Goals.Single().Open);
        raid.Hit(Player, new QuestRaider(Player + 1, default, static number => number == Snowball));
        Assert.False(player.Goals.Single().Open);
    }

    /// <summary>
    /// When this fails for a goal, <c>content/quests.json</c> marks one as <c>notCounted</c> that raids count or a quest can do
    /// without, or lacks the mark on one that is needed.
    /// </summary>
    [Fact]
    public void Every_quest_can_be_finished_and_only_the_goals_that_need_it_are_marked()
    {
        HashSet<int> uncounted = [.. s_missing];
        Assert.All(Quests, quest =>
        {
            int[] marked = [.. quest.Goals.Values.Where(goal => goal.NotCounted).Select(goal => goal.Id)];
            Assert.True(Finished(marked), quest.Description.Title);
            Assert.All(marked, goal =>
            {
                Assert.Contains(goal, uncounted);
                Assert.False(Finished([.. marked.Except([goal])]), $"{quest.Description.Title}: {goal}");
            });
            return;

            bool Finished(int[] done) => quest.Root.IsDone(goal => uncounted.Contains(goal) && !done.Contains(goal) ? 0 : int.MaxValue);
        });
    }

    // What a map has for goals.
    private sealed class Reach(GameDataSet data, MapData map)
    {
        private readonly long _map = data.RaidMaps.Single(known => known.World == map.WorldName).LocationAssetId;

        // The uses that count: of the objects for players on a quest, and those the raid counts for everyone.
        private readonly HashSet<string> _uses =
        [
            .. map.QuestObjects.SelectMany(placed => placed.Interactions).Where(use => use is { Location: not null, Interaction: not null }).SelectMany(use => use.Quests),
            .. data.Loot.ContainerClasses.SelectMany(container => container.Interactions),
            .. data.Loot.ContainerClasses.Where(container => data.QuestTargets.Classes.ContainsKey(container.Container.Class))
                .SelectMany(container => data.QuestTargets.Classes[container.Container.Class]).Where(use => !use.Limited).SelectMany(use => use.Quests),
            .. map.Husks?.Models.SelectMany(Searches) ?? [],
            .. data.CrashedArcs.Values.SelectMany(arc => Searches(arc.Husk)),
            .. data.LandedProbes.Values.SelectMany(probe => Searches(probe.Probe.Husk)),
            .. map.SupplyDepots is { } depots ? depots.Deliveries.Concat(depots.Container.Interactions) : [],
            GameNames.Interactions.BreachDoor, GameNames.Interactions.RetrieveBunkerData, GameNames.Interactions.PowerHarvesterCore, GameNames.Interactions.LootRaider,
        ];

        private readonly QuestPlaces _places = QuestPlaces.Of(data.QuestTargets, map);
        private readonly PhotoTargets _photos = PhotoTargets.Of(data.QuestTargets, map);

        public bool Reaches(QuestGoal asked)
        {
            RaidGoal goal = RaidGoal.Of(asked, _map, asked.MapCondition);
            return (goal.Place == 0 || Areas(goal.Place).Any()) && goal.Kind switch
            {
                RaidGoalKind.Visit => Areas(goal.Target).Any(area => area.CountsVisits),
                RaidGoalKind.Use => data.QuestTargets.ById.TryGetValue(goal.Target, out QuestTarget? target) && _uses.Contains(target.Name),
                RaidGoalKind.Hit => (goal.RaiderDamageCounts || Enemies(goal).Any()) && data.Items.ThrowablesByTechnicalName.Values.Any(thrown => WorldGrenades.IsImpact(thrown) && data.QuestTargets.IsItem(goal.Item, data.Items.ByTechnicalName[thrown.TechnicalName])),
                RaidGoalKind.TakeDamage => goal.Lightning || Enemies(goal).Any(),
                RaidGoalKind.DamageRiding when !Enemies(goal.Mount).Any() => false,
                RaidGoalKind.Kill or RaidGoalKind.Damage or RaidGoalKind.DamageAtOnce or RaidGoalKind.KillAtOnce or RaidGoalKind.DamageRiding => (goal.RaiderDamageCounts || Enemies(goal).Any()) && data.Items.All.Any(item => data.QuestTargets.IsItem(goal.Item, item) && Damages(item)),
                RaidGoalKind.BreakPart => Enemies(goal).Any(arc => data.ArcDamage.ByClass.TryGetValue(arc.Class.Class, out ArcDamageModel? model)
                    && model.Parts.Any(part => QuestTargets.IsPart(goal.Part, part.Tags))),
                RaidGoalKind.Ping => Enemies(goal).Any() || Areas(goal.Target).Any(),
                RaidGoalKind.Photo => _photos.Find(goal.Target).Any(target => goal.Place == 0 || _places.Contains(goal.Place, target.Location)),
                RaidGoalKind.Own or RaidGoalKind.Heal => Has(goal.Item),
                RaidGoalKind.Extract => true,
                _ => false,
            };
        }

        private static IEnumerable<string> Searches(HuskModel husk) => husk.Containers.SelectMany(container => container.Container.Interactions);

        private IEnumerable<MapQuestArea> Areas(long id) => data.QuestTargets.ById.TryGetValue(id, out QuestTarget? target) ? map.QuestAreas.Of(target.Name) : [];

        private IEnumerable<ArcClass> Enemies(RaidGoal goal) => Enemies(goal.Target);

        private IEnumerable<ArcClass> Enemies(long id) => Arcs.All.Where(arc => data.QuestTargets.IsArc(id, arc.Class.Class));

        // Weapons, with what they fire, the Raider Tool, mines and the grenades raids have.
        private bool Damages(ItemDefinition item) =>
            data.Items.FirearmsByClass.ContainsKey(item.ItemClass) || data.Items.JumpMinesByTechnicalName.ContainsKey(item.TechnicalName) || item.TechnicalName == GameNames.Items.RaiderTool
            || (data.Items.ThrowablesByTechnicalName.TryGetValue(item.TechnicalName, out ThrowableDefinition? thrown) && thrown.Blast?.Damage is not null
                && (WorldGrenades.IsStandardTimed(thrown) || WorldGrenades.IsImpact(thrown)));

        private bool Has(long item) => data.Items.All.Any(known => data.QuestTargets.IsItem(item, known));
    }
}
