using Ares.Common.Control;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Players;

namespace Ares.Host;

/// <summary>Recovers inventory locks even when no game client is connected.</summary>
internal sealed class InventoryReservationRecovery(PlayerRegistry players, TimeProvider time) : BackgroundService
{
    // Why each player's data could not be read, so that every reason is logged once and not at every check.
    private readonly Dictionary<long, string> _unreadable = [];

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // Complete the first check before Host starts accepting requests and console commands.
        await ReconcileAsync(cancellationToken).ConfigureAwait(false);
        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(2), time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await ReconcileAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        foreach (PlayerServices player in players.Loaded)
        {
            try
            {
                await player.Matchmaking.ReconcileInventoryAsync(cancellationToken).ConfigureAwait(false);
                _unreadable.Remove(player.Account.UserId);
            }
            catch (InvalidDataException error)
            {
                if (_unreadable.GetValueOrDefault(player.Account.UserId) != error.Message)
                {
                    _unreadable[player.Account.UserId] = error.Message;
                    players.ReportUnreadable(player.Account.UserId, error);
                }
            }
            catch (Exception error) when (error is AllocationUnavailableException or PersistenceException)
            {
                // Host can start before Raid. Keep the lock until Raid confirms the old ticket is
                // gone, and retry after Raid and storage become usable; a Host restart alone proves nothing.
            }
        }
    }
}
