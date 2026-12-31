using System.Net;
using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.RewardPasses;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>The Reward Passes: what points do, what the levels give, and choosing a pass.</summary>
public sealed class RewardPassTests : IDisposable
{
    // Each level costs 100. The first pass gives wires, a cosmetic part and oil, the second wires twice. The third is over.
    private const long First = 1000;
    private const long Second = 2000;
    private const long Over = 3000;
    private const string Part = "DA_OI_Synthetic_Part";

    private static readonly DateTimeOffset s_now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Points_go_into_the_pass_first_and_give_what_they_reach_when_it_is_claimed()
    {
        InventoryStore store = Create(points: 150);

        BattlePassReconcileResponse filled = store.FillRewardPass(s_now);

        Assert.Equal([(First, true, 0), (Second, false, 0)], States(filled));
        Assert.Equal((0, 150, 0), (Points(store), Points(store, 0), Stash(store, ItemTechnicalNames.Wires)));
        Assert.Equal([First + 1, Second + 1], store.Inventory.Unlocks.Where(asset => asset is First + 1 or Second + 1));

        BattlePassReconcileResponse claimed = store.ClaimRewardPass(s_now);

        Assert.Equal([(First, true, 1), (Second, false, 0)], States(claimed));
        Assert.Equal((0, 50, 5), (Points(store), Points(store, 0), Stash(store, ItemTechnicalNames.Wires)));
        Assert.Equal(5, Assert.Single(claimed.Changeset.Items.Created).Amount);

        long revision = store.Inventory.Revision;
        InventoryStore restarted = Reload(store.Catalog);
        Assert.Same(Changeset.Empty, restarted.ClaimRewardPass(s_now).Changeset);
        Assert.Equal(revision, restarted.Inventory.Revision);
        Assert.Equal([First + 10], restarted.RewardPasses(s_now).BattlePassStates[0].ClaimedEntries);
    }

    [Fact]
    public void What_a_finished_pass_does_not_take_goes_into_the_next_and_then_waits()
    {
        InventoryStore store = Create(points: 350);

        Assert.Equal([(First, false, 3), (Second, true, 0)], States(store.ClaimRewardPass(s_now)));
        Assert.Equal((0, 0, 50), (Points(store), Points(store, 0), Points(store, 1)));
        Assert.Contains(SyntheticHost.Data.Cosmetics.ByName[Part].AssetId, store.Inventory.Cosmetics!.Owned);

        Give(store, points: 400);
        Assert.Equal([(First, false, 3), (Second, true, 2)], States(store.ClaimRewardPass(s_now)));
        Assert.Equal((250, 0, 0), (Points(store), Points(store, 0), Points(store, 1)));
    }

    [Fact]
    public void A_reward_without_room_waits_with_its_points()
    {
        InventoryStore store = Create(points: 200);
        IReadOnlyList<OwnedItem> full = [.. Enumerable.Range(0, store.Catalog.StashCapacity(store.Inventory.Stash)).Select(_ => Item(ItemTechnicalNames.MetalParts, 1000))];
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = full } }, store.Inventory.Revision);

        // The cosmetic of the second level would have room, but comes after the wires of the first.
        Assert.Equal([(First, true, 0), (Second, false, 0)], States(store.ClaimRewardPass(s_now)));
        Assert.Equal(200, Points(store, 0));

        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
        Assert.Equal([(First, true, 2), (Second, false, 0)], States(store.ClaimRewardPass(s_now)));
        Assert.Equal(0, Points(store, 0));
    }

    [Fact]
    public void A_player_chooses_the_pass_and_keeps_the_points_of_the_other()
    {
        InventoryStore store = Create(points: 50);
        _ = store.ClaimRewardPass(s_now);
        Give(store, points: 200);

        BattlePassReconcileResponse chosen = Assert.IsType<BattlePassReconcileResponse>(store.ChooseRewardPass(Second, s_now).Body);

        // The second pass is done with them, so the next points go on with the first.
        Assert.Equal([(First, true, 0), (Second, false, 2)], States(chosen));
        Assert.Equal((50, 0), (Points(store, 0), Points(store, 1)));
        foreach (long pass in new[] { Second, Over, 7 })
        {
            Refused("battlepass_not_open", store.ChooseRewardPass(pass, s_now));
        }

        Give(store, points: 50);
        Assert.Equal([(First, true, 1), (Second, false, 2)], States(store.ClaimRewardPass(s_now)));
    }

    [Fact]
    public void Nothing_changes_while_a_raid_is_reserved()
    {
        InventoryStore store = Create(points: 100);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);

        Assert.Same(Changeset.Empty, store.FillRewardPass(s_now).Changeset);
        Assert.Same(Changeset.Empty, store.ClaimRewardPass(s_now).Changeset);
        Refused("inventory_reserved_for_raid", store.ChooseRewardPass(Second, s_now));
        Assert.Equal(100, Points(store));

        _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []), s_now);
        Assert.Equal([(First, true, 1), (Second, false, 0)], States(store.ClaimRewardPass(s_now)));
    }

    [Fact]
    public void The_client_is_told_of_the_parts_of_an_item_as_items_in_its_slots()
    {
        RewardPassItem outfit = new(1, Parts: [new RewardPassItem(2, Hidden: true), new RewardPassItem(3)]);

        QuestRewardPackage package = RewardPassBook.Package(new RewardPassEntry(1, 1, 100, [new RewardPassItem(3)], Shown: [outfit]));

        Assert.Equal([(3, "", 0)], package.RewardedItems!.Select(item => (item.GameAssetId, item.AliasInstanceId, item.Slots.Count)));
        Assert.Equal([(1, "", false), (2, "part-1", true), (3, "part-2", false)], package.DisplayItems!.Select(item => (item.GameAssetId, item.AliasInstanceId, item.HideInUi)));
        Assert.Equal(["part-1", "part-2"], package.DisplayItems![0].Slots);
    }

    [RealDataFact]
    public async Task The_menu_fills_claims_and_chooses_a_pass()
    {
        await using HostHarness host = new();
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        IReadOnlyList<RewardPass> passes = host.Catalog.RewardPasses.Passes;
        JsonElement defined = (await HostHarness.Json(await host.Get(ProgressionPaths.GameData, bearer))).GetProperty("battlepass-description").GetProperty("BattlePasses");
        Assert.Equal(passes.Select(pass => pass.BattlePassId), defined.EnumerateArray().Select(pass => pass.GetProperty("BattlePassID").GetInt64()));

        Assert.False(Active(await host.Get(ProgressionPaths.BattlePasses, bearer), passes[0]));
        Assert.True(Active(await host.Post(ProgressionPaths.ReconcileBattlePass, new { }, bearer), passes[0]));
        Assert.True(Active(await host.Post(ProgressionPaths.AutoClaimBattlePass, new { battlePassIds = Array.Empty<long>() }, bearer), passes[0]));
        Assert.True(Active(await host.Post(ProgressionPaths.SetActiveBattlePass, new SetActiveBattlePassRequest(passes[1].BattlePassId), bearer), passes[1]));
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Post(ProgressionPaths.SetActiveBattlePass, new SetActiveBattlePassRequest(7), bearer)).StatusCode);
        return;

        static bool Active(HttpResponseMessage reply, RewardPass pass) => HostHarness.Json(reply).Result.GetProperty("battlePassStates").EnumerateArray()
            .Single(state => state.GetProperty("battlePassId").GetInt64() == pass.BattlePassId).GetProperty("isActive").GetBoolean();
    }

    [RealDataFact]
    public void Every_free_reward_of_the_shipped_passes_can_be_given()
    {
        InventoryStore store = Reload(TestCatalog.Real);
        IReadOnlyList<RewardPass> open = [.. store.Catalog.RewardPassBook.Open(s_now.ToUnixTimeSeconds())];
        Assert.Equal(["Frozen Trail", "Legacy"], open.Select(pass => pass.Name));

        for (int level = 0; level < 200; level++)
        {
            store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
            Give(store, points: 150, store.Catalog.RewardPasses.PointsFrom);
            _ = store.ClaimRewardPass(s_now);
        }

        Assert.All(open, pass => Assert.Empty(RewardPassBook.Left(pass, store.Inventory.RewardPasses)));
        HashSet<long> shown = [.. store.Snapshot.Items.Select(item => item.GameAssetId)];
        long[] kept = [.. open.SelectMany(pass => pass.Entries).Where(entry => !entry.Premium).SelectMany(entry => entry.Rewards).Select(reward => reward.Item).Where(store.Catalog.IsUnlock)];
        Assert.Equal(10, kept.Length);
        Assert.All(kept, asset => Assert.Contains(asset, shown));
    }

    private static IEnumerable<(long Pass, bool Active, int Claimed)> States(BattlePassReconcileResponse response) =>
        response.BattlePassStates.Select(state => (state.BattlePassId, state.IsActive, state.ClaimedEntries.Count));

    // The points a player earned, or the ones in the first or second pass.
    private static long Points(InventoryStore store, int? pass = null) =>
        store.Inventory.Wallet.Where(item => item.Type == SyntheticHost.PassCurrencies[pass ?? 2]).Sum(item => item.Quantity);

    private static long Stash(InventoryStore store, string type) => store.Inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    private static OwnedItem Item(string type, long quantity) =>
        new(Guid.NewGuid().ToString("D"), type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private static void Give(InventoryStore store, long points, string? currency = null) => store.AddItem(currency ?? SyntheticHost.PassCurrencies[2], s_now, points);

    private static void Refused(string error, ServiceReply reply) => Assert.Equal(error, Assert.IsType<ErrorResponse>(reply.Body).Error);

    private InventoryStore Create(long points)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        RewardPassItem wires = new(SyntheticHost.Asset(ItemTechnicalNames.Wires), 5);
        TestRewardPasses.Write(directory, SyntheticHost.PassCurrencies[2],
            TestRewardPasses.Pass(First, SyntheticHost.PassCurrencies[0], wires, new RewardPassItem(SyntheticHost.Data.Cosmetics.ByName[Part].AssetId),
                new RewardPassItem(SyntheticHost.Asset(ItemTechnicalNames.Oil))),
            TestRewardPasses.Pass(Second, SyntheticHost.PassCurrencies[1], wires, wires),
            TestRewardPasses.Pass(Over, SyntheticHost.PassCurrencies[1], wires) with { EndAt = 1 });
        InventoryStore store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] }, Wallet = [Item(SyntheticHost.PassCurrencies[2], points)] }, store.Inventory.Revision);
        return store;
    }

    private InventoryStore Reload(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
