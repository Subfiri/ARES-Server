using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;

namespace Ares.Host.Tests;

public sealed class FreeLoadoutEdgeTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Double_queue_guard_rejects_second_ticket_and_preserves_original_reservation()
    {
        using TestDatabase database = new();
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);

        FreeLoadoutConfig config = new(AresContent.Load(FindContentDirectory()).FreeLoadout);
        string firstTicket = Guid.NewGuid().ToString("D");
        string secondTicket = Guid.NewGuid().ToString("D");

        PlayerLoadout first = store.Reserve(firstTicket, config.BuildLoadoutState(s_now, _ => 2));
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => store.Reserve(secondTicket, config.BuildLoadoutState(s_now, _ => 0)));

        Assert.Equal("The inventory is reserved for another ticket", error.Message);
        Assert.Equal(firstTicket, store.ReservedTicketId);
        Assert.Equal(first.Items.Select(i => i.InstanceId), store.Reserve(firstTicket).Items.Select(i => i.InstanceId));
    }

    [Fact]
    public void Retrying_same_ticket_returns_persisted_free_loadout_without_rerolling()
    {
        using TestDatabase database = new();
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);

        FreeLoadoutConfig config = new(AresContent.Load(FindContentDirectory()).FreeLoadout);
        string ticket = Guid.NewGuid().ToString("D");

        PlayerLoadout initial = store.Reserve(ticket, config.BuildLoadoutState(s_now, _ => 2));
        PlayerLoadout retry = store.Reserve(ticket, config.BuildLoadoutState(s_now, _ => 0));

        Assert.Equal(initial.Items.Select(i => i.InstanceId), retry.Items.Select(i => i.InstanceId));
        Assert.Equal(initial.Items.Select(i => i.GameAssetId), retry.Items.Select(i => i.GameAssetId));
    }

    [Fact]
    public void Releasing_stale_ticket_does_not_drop_active_free_loadout_reservation()
    {
        using TestDatabase database = new();
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);

        FreeLoadoutConfig config = new(AresContent.Load(FindContentDirectory()).FreeLoadout);
        string activeTicket = Guid.NewGuid().ToString("D");
        string staleTicket = Guid.NewGuid().ToString("D");

        _ = store.Reserve(activeTicket, config.BuildLoadoutState(s_now, _ => 2));
        store.Release(staleTicket);

        Assert.Equal(activeTicket, store.ReservedTicketId);
    }

    [Fact]
    public void Cancel_mid_handshake_releases_free_loadout_and_allows_requeue()
    {
        using TestDatabase database = new();
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);

        PlayerInventory before = store.Inventory;
        FreeLoadoutConfig config = new(AresContent.Load(FindContentDirectory()).FreeLoadout);
        string cancelledTicket = Guid.NewGuid().ToString("D");
        string nextTicket = Guid.NewGuid().ToString("D");

        _ = store.Reserve(cancelledTicket, config.BuildLoadoutState(s_now, _ => 2));
        store.Release(cancelledTicket);

        Assert.Null(store.ReservedTicketId);
        Assert.Equal(before.Stash.Items.Select(i => i.InstanceId), store.Inventory.Stash.Items.Select(i => i.InstanceId));

        PlayerLoadout next = store.Reserve(nextTicket, config.BuildLoadoutState(s_now, _ => 0));
        Assert.Equal(nextTicket, store.ReservedTicketId);
        Assert.NotEmpty(next.Items);
    }

    [Fact]
    public async Task BackendGate_serializes_concurrent_start_and_cancel_transitions()
    {
        BackendGate gate = new();
        int active = 0;
        int maxConcurrent = 0;
        try
        {
            Task[] tasks = [.. Enumerable.Range(0, 6).Select(async _ =>
            {
                using BackendGate.Releaser lease = await gate.EnterAsync();
                int current = Interlocked.Increment(ref active);
                int observed;
                do
                {
                    observed = maxConcurrent;
                }
                while (current > observed && Interlocked.CompareExchange(ref maxConcurrent, current, observed) != observed);

                await Task.Yield();
                Interlocked.Decrement(ref active);
            })];

            await Task.WhenAll(tasks);
        }
        finally
        {
            gate.Dispose();
        }
        Assert.Equal(1, maxConcurrent);
        Assert.Equal(0, active);
    }

    private static string FindContentDirectory()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "content");
            if (File.Exists(Path.Combine(candidate, "free-loadout.json")))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find content/free-loadout.json");
    }
}
