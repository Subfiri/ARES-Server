using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>What an interaction of a console of the Hidden Bunker does.</summary>
public enum BunkerDownloadRole
{
    /// <summary>It starts a download.</summary>
    Start,

    /// <summary>It retrieves the data.</summary>
    Retrieve,
}

/// <summary>A player using an interaction of a console.</summary>
/// <param name="Player">User id of the player.</param>
/// <param name="Squad">Their squad: user id of its first player.</param>
/// <param name="PressedAt">Server world time of the press.</param>
public readonly record struct BunkerDownloadHold(long Player, long Squad, double PressedAt);

/// <summary>A console of the Hidden Bunker in one raid.</summary>
/// <param name="State">Its state.</param>
/// <param name="ChangedAt">Server world time the state started, in seconds.</param>
/// <param name="Retrieved">Whether its data was retrieved last, and not lost.</param>
/// <param name="Hold">The player using its interaction now, or null.</param>
public sealed record BunkerConsole(BunkerDownloadState State, double ChangedAt, bool Retrieved = false, BunkerDownloadHold? Hold = null)
{
    /// <summary>State of one of its interactions.</summary>
    /// <param name="role">What the interaction does.</param>
    /// <returns>The state.</returns>
    public CurrentInteractionState Interaction(BunkerDownloadRole role) => (role, State) switch
    {
        (BunkerDownloadRole.Start, BunkerDownloadState.Idle) or (BunkerDownloadRole.Retrieve, BunkerDownloadState.RetrieveData) =>
            Hold is null ? CurrentInteractionState.Idle : CurrentInteractionState.Ongoing,
        (BunkerDownloadRole.Start, BunkerDownloadState.Download) => CurrentInteractionState.SuccessDisabled,
        (BunkerDownloadRole.Retrieve, BunkerDownloadState.Reboot) when Retrieved => CurrentInteractionState.SuccessDisabled,
        _ => CurrentInteractionState.Disabled,
    };
}

/// <summary>
/// The consoles in the Hidden Bunker of one raid, shared by its connections. A player starts a download, which runs while
/// someone is near and fails once nobody is. Then anyone can retrieve the data for a while. The console reboots after that,
/// and a squad that retrieved its data cannot use it again.
/// </summary>
public sealed class BunkerDownloadStates
{
    private readonly BunkerDownloads _downloads;
    private readonly Func<BunkerDownloadPoint, bool> _attended;
    private readonly BunkerConsole[] _consoles;

    // Server world time from which a download of each console brings ARCs again.
    private readonly double[] _readyAt;
    private readonly List<(int Console, long Squad)> _retrieved = [];
    private readonly Queue<BunkerCall> _calls = [];

    private BunkerDownloadStates(BunkerDownloads downloads, Func<BunkerDownloadPoint, bool> attended)
    {
        _downloads = downloads;
        _attended = attended;
        _consoles = [.. downloads.Points.Select(_ => new BunkerConsole(BunkerDownloadState.Idle, 0))];
        _readyAt = [.. downloads.Points.Select(_ => double.NegativeInfinity)];
    }

    /// <summary>The consoles, in the order of the map's.</summary>
    public IReadOnlyList<BunkerConsole> Consoles => _consoles;

    /// <summary>The consoles whose data a squad retrieved, in order: it cannot use them again.</summary>
    public IReadOnlyList<(int Console, long Squad)> Retrieved => _retrieved;

    /// <summary>The consoles of a raid.</summary>
    /// <param name="bunker">The map's Hidden Bunker, or null on a map without it.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="attended">Whether a player is near enough to a console for its download to go on.</param>
    /// <returns>The consoles, or null when the raid has none.</returns>
    public static BunkerDownloadStates? Of(HiddenBunker? bunker, IReadOnlyCollection<string> activeDataLayers, Func<BunkerDownloadPoint, bool> attended)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(attended);
        return bunker is not null && activeDataLayers.Contains(bunker.DataLayer) ? new BunkerDownloadStates(bunker.Downloads, attended) : null;
    }

    /// <summary>What the map says about a console.</summary>
    /// <param name="index">Index of the console.</param>
    /// <returns>The console.</returns>
    public BunkerDownloadPoint Point(int index) => _downloads.Points[index];

    /// <summary>What an interaction of the consoles is like.</summary>
    /// <param name="role">What it does.</param>
    /// <returns>The interaction.</returns>
    public BunkerInteraction Interaction(BunkerDownloadRole role) => role == BunkerDownloadRole.Start ? _downloads.Start : _downloads.Retrieve;

    /// <summary>Whether a squad can use an interaction of a console now.</summary>
    /// <param name="index">Index of the console.</param>
    /// <param name="role">What the interaction does.</param>
    /// <param name="squad">The squad: user id of its first player.</param>
    /// <returns>False while the interaction is off or someone uses it, and once the squad retrieved the console's data.</returns>
    public bool Usable(int index, BunkerDownloadRole role, long squad) =>
        _consoles[index].Interaction(role) == CurrentInteractionState.Idle && !_retrieved.Contains((index, squad));

    /// <summary>A player starts using an interaction of a console; ignored while they cannot.</summary>
    /// <param name="index">Index of the console.</param>
    /// <param name="role">What the interaction does.</param>
    /// <param name="hold">The player and the time of the press.</param>
    /// <returns>Whether the player uses it now.</returns>
    public bool Hold(int index, BunkerDownloadRole role, BunkerDownloadHold hold)
    {
        if (!double.IsFinite(hold.PressedAt) || !Usable(index, role, hold.Squad))
        {
            return false;
        }

        _consoles[index] = _consoles[index] with { Hold = hold };
        return true;
    }

    /// <summary>A player lets go of a console before the interaction succeeded: it is usable again.</summary>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether the player used one.</returns>
    public bool Release(long player)
    {
        int index = Array.FindIndex(_consoles, console => console.Hold?.Player == player);
        if (index < 0)
        {
            return false;
        }

        _consoles[index] = _consoles[index] with { Hold = null };
        return true;
    }

    /// <summary>
    /// The next started download for which no ARCs have been called yet. One that starts too soon after its console last
    /// brought ARCs brings none.
    /// </summary>
    /// <param name="call">The console and the player who started it.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeCall(out BunkerCall call) => _calls.TryDequeue(out call);

    /// <summary>Whether ARCs hear a console's download.</summary>
    /// <param name="index">Index of the console.</param>
    /// <param name="world">Server world time, in seconds.</param>
    /// <returns>True while a download runs, until its noise ends.</returns>
    public bool Loud(int index, double world) => double.IsFinite(world) && _consoles[index] is { State: BunkerDownloadState.Download } console && world < console.ChangedAt + _downloads.NoiseSeconds;

    /// <summary>Moves the consoles on to where the time puts them, each change at its exact time.</summary>
    /// <param name="world">Server world time, in seconds.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int index = 0; index < _consoles.Length; index++)
        {
            while (Next(index, world) is { } next)
            {
                _consoles[index] = next;
            }
        }
    }

    // The console after its next change, or null when nothing changes yet.
    private BunkerConsole? Next(int index, double world)
    {
        BunkerConsole console = _consoles[index];
        switch (console.State)
        {
            case BunkerDownloadState.Idle when console.Hold is { } start && _downloads.Start.EndsAt(start.PressedAt) is var started && world >= started:
                Call(index, start.Player, started);
                return new BunkerConsole(BunkerDownloadState.Download, started);
            case BunkerDownloadState.Download when world >= console.ChangedAt + _downloads.DownloadSeconds:
                return new BunkerConsole(BunkerDownloadState.RetrieveData, console.ChangedAt + _downloads.DownloadSeconds);
            case BunkerDownloadState.Download when !_attended(_downloads.Points[index]):
                return new BunkerConsole(BunkerDownloadState.Reboot, world);
            case BunkerDownloadState.RetrieveData when console.Hold is { } retrieval:
                double retrieved = _downloads.Retrieve.EndsAt(retrieval.PressedAt);
                if (world < retrieved)
                {
                    return null;
                }

                _retrieved.Add((index, retrieval.Squad));
                return new BunkerConsole(BunkerDownloadState.Reboot, retrieved, Retrieved: true);
            case BunkerDownloadState.RetrieveData when world >= console.ChangedAt + _downloads.RetrieveSeconds:
                return new BunkerConsole(BunkerDownloadState.Reboot, console.ChangedAt + _downloads.RetrieveSeconds);
            case BunkerDownloadState.Reboot when RebootedAt(console) is var idle && world >= idle:
                return new BunkerConsole(BunkerDownloadState.Idle, idle);
            default:
                return null;
        }
    }

    // Calls ARCs for a download, unless its console brought some too short a time ago.
    private void Call(int index, long player, double started)
    {
        if (started < _readyAt[index])
        {
            return;
        }

        _calls.Enqueue(new BunkerCall(index, player));
        _readyAt[index] = started + _downloads.EnemyCooldownSeconds;
    }

    private double RebootedAt(BunkerConsole console) =>
        console.ChangedAt + (console.Retrieved ? _downloads.RebootAfterRetrievalSeconds : _downloads.RebootAfterFailureSeconds);
}
