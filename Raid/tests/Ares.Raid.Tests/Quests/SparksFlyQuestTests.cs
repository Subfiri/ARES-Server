using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.Tests.World;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.Quests;

/// <summary>Verifies <c>Apollo — Sparks Fly</c> (<c>370879218</c>) credits sticky vs. standard timed grenade kills on Hornets.</summary>
public sealed class SparksFlyQuestTests
{
    private const string Cell = "/Game/Synthetic/Cells/SparksFly";
    private const int SparksFlyQuest = 370879218;
    private const int AnyGrenadeHornet = 142010260;
    private const int StickyGrenadeHornet = 826225862;
    private const long HornetTargetId = 664422097;

    private static readonly Lazy<RaidGameData> s_raid = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    private static ItemDefinition HeGrenade => TestGameData.Data.Items.ByTechnicalName["DA_Item_HEGrenade"];

    [Fact]
    public void Trigger_nade_kill_on_hornet_credits_both_sparks_fly_goals()
    {
        ScriptedRaiders raid = StartRaid(out ScriptedPlayer player, out WorldArc hornet);
        Vector3D at = player.Raid.Arcs.Pose(hornet).Location;
        JumpMineBlast lethal = TriggerNadeDefaults.Blast with
        {
            Area = TriggerNadeDefaults.Blast.Area with { Radius = 5000 },
            Damage = TriggerNadeDefaults.Blast.Damage! with { Amount = 100_000 },
            HurtsOwner = false,
        };

        RoundShooter owner = new(player.Member.Id, checked((uint)player.Player.Pawn), player.Player.AiTarget, player.Member.Motion?.Motion.Position ?? at, player.Member.Vanished);
        RaidTriggerNade nade = player.Raid.TriggerNades.Place(owner, at, default, player.Raid.WorldSeconds(player.Now), lethal);
        Assert.True(player.Raid.TriggerNades.RemoteUse(nade.Index, player.Raid.WorldSeconds(player.Now)));

        raid.Run(TriggerNadeDefaults.DetonationDelaySeconds + 0.5);

        Assert.Equal(TriggerNadePhase.Detonated, nade.Phase);
        Assert.True(player.Raid.Arcs.IsWreck(hornet));
        Assert.Equal((1, 1), player.Member.Quests.Amount(AnyGrenadeHornet));
        Assert.Equal((1, 1), player.Member.Quests.Amount(StickyGrenadeHornet));
    }

    [Fact]
    public void Heavy_fuze_grenade_kill_on_hornet_credits_only_any_grenade_goal()
    {
        ScriptedRaiders raid = StartRaid(out ScriptedPlayer player, out WorldArc hornet);
        Assert.SkipUnless(player.Raid.GameData.Data.Items.ThrowablesByTechnicalName.TryGetValue(HeGrenade.TechnicalName, out ThrowableDefinition? kind), "The game data has no throwables.");
        JumpMineBlast lethal = kind.Blast! with
        {
            Area = kind.Blast.Area with { Radius = 5000 },
            Damage = kind.Blast.Damage! with { Amount = 100_000 },
            HurtsOwner = false,
        };

        player.Raid.ThrowGrenade(player.Member, new ThrownGrenade(kind with { FuseSeconds = 0.1, Blast = lethal }, Guid.NewGuid(), Frame: 0), view: null, player.Now);
        raid.Run(1);

        Assert.True(player.Raid.Arcs.IsWreck(hornet));
        Assert.Equal((1, 1), player.Member.Quests.Amount(AnyGrenadeHornet));
        Assert.Equal((0, 0), player.Member.Quests.Amount(StickyGrenadeHornet));
    }

    private static ScriptedRaiders StartRaid(out ScriptedPlayer player, out WorldArc hornet)
    {
        _ = RealGameData.Require();
        PlayerLoadout loadout = WeaponTests.WithWeapons() with
        {
            Quests = [new AcceptedQuest(SparksFlyQuest, [])],
        };
        player = new ScriptedPlayer(gameData: s_raid.Value, party: [42], loadout: loadout);
        ScriptedRaiders raid = new(player);
        player.ReportVisible((Cell, true, false));
        raid.Run(1);

        Vector3D at = player.Member.Spawn.Location;
        hornet = player.Raid.Arcs.Spawn(Arcs.Hornet, at with { X = at.X + 800, Z = at.Z + 300 }, default)!;
        Assert.Equal(AdminRefusal.None, player.Operator.ForceArcAlertness(hornet.Index, ArcAiState.Idle, null));
        raid.Run(1);
        return raid;
    }

    private static RaidGameData Create()
    {
        _ = RealGameData.Require();
        string directory = Path.Combine(Path.GetTempPath(), "ares-sparks-fly-" + Guid.NewGuid().ToString("N"));
        try
        {
            ShippedContent.CopyTo(directory);
            AresContent content = AresContent.Load(directory);
            QuestTargets targets = new SyntheticGameData().With(data => data with
            {
                QuestEnemies = [new QuestEnemy(Arcs.Hornet.Class.Class, HornetTargetId, [])],
                QuestItemGroups =
                [
                    new QuestItemGroups("DA_Item_HEGrenade", ["Quest.Groups.Items.Grenade"]),
                    new QuestItemGroups("DA_Item_BasicStickyGrenade", ["Quest.Groups.Items.Grenade", "Quest.Groups.Items.StickyGrenade"]),
                    new QuestItemGroups(TriggerNadeDefaults.TechnicalName, ["Quest.Groups.Items.Grenade", "Quest.Groups.Items.StickyGrenade"]),
                ],
            }).Build().QuestTargets;
            return SyntheticHarvester.EmptyMap(Cell, static map => map, content, targets);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
