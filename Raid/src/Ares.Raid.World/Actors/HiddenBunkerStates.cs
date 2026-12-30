using System.Collections.Immutable;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>What an interaction of an antenna of the Hidden Bunker does.</summary>
public enum BunkerAntennaRole
{
    /// <summary>It requests the connection.</summary>
    Request,

    /// <summary>It activates the antenna once connected.</summary>
    Activate,
}

/// <summary>A player using an interaction of an antenna, pressed or held.</summary>
/// <param name="Player">User id of the player.</param>
/// <param name="PressedAt">Server world time of the press.</param>
public readonly record struct BunkerHold(long Player, double PressedAt);

/// <summary>An antenna of the Hidden Bunker in one raid.</summary>
/// <param name="Spot">Where it stands.</param>
/// <param name="State">Its state.</param>
/// <param name="ChangedAt">Server world time the state started, in seconds.</param>
/// <param name="Hold">The player holding its interaction now, or null.</param>
public sealed record BunkerAntenna(BunkerAntennaSpot Spot, BunkerAntennaState State, double ChangedAt, BunkerHold? Hold = null)
{
    /// <summary>State of the interaction that requests the connection.</summary>
    public CurrentInteractionState Request => (State, Hold) switch
    {
        (BunkerAntennaState.Idle, null) => CurrentInteractionState.Idle,
        (BunkerAntennaState.Idle, _) => CurrentInteractionState.Ongoing,
        _ => CurrentInteractionState.SuccessDisabled,
    };

    /// <summary>State of the interaction that activates it.</summary>
    public CurrentInteractionState Activation => (State, Hold) switch
    {
        (BunkerAntennaState.ConnectionEstablished, null) => CurrentInteractionState.Idle,
        (BunkerAntennaState.ConnectionEstablished, _) => CurrentInteractionState.Ongoing,
        (BunkerAntennaState.Activated, _) => CurrentInteractionState.SuccessDisabled,
        _ => CurrentInteractionState.Disabled,
    };

    /// <summary>State of one of its interactions.</summary>
    /// <param name="role">What the interaction does.</param>
    /// <returns>The state.</returns>
    public CurrentInteractionState Interaction(BunkerAntennaRole role) => role == BunkerAntennaRole.Request ? Request : Activation;
}

/// <summary>A player used a device of the Hidden Bunker that brings ARCs: they come for them.</summary>
/// <param name="Device">Index of the antenna or console.</param>
/// <param name="Player">User id of the player.</param>
public readonly record struct BunkerCall(int Device, long Player);

/// <summary>
/// The Hidden Bunker of one raid, shared by its connections. The raid has one antenna per direction. A player holds an
/// antenna's interaction to request its connection, which stands after a while; pressing the other one then activates it.
/// Once enough antennas are activated, in any order, the bunker's main door gets power: every player is told, and
/// some time later it unlocks and opens.
/// </summary>
public sealed class HiddenBunkerStates
{
    // Keeps the pick of the antennas apart from the raid's others.
    private const int AntennaSalt = 0x42756E6B;

    private readonly HiddenBunker _bunker;
    private readonly DoorStates _doors;
    private readonly BunkerDoors _entrance;
    private readonly BunkerAntenna[] _antennas;
    private readonly Queue<BunkerCall> _calls = [];
    private readonly List<BunkerDirection?> _announcements = [];

    private HiddenBunkerStates(HiddenBunker bunker, DoorStates doors, BunkerDoors entrance, int seed)
    {
        _bunker = bunker;
        _doors = doors;
        _entrance = entrance;
        Random random = new(seed ^ AntennaSalt);
        _antennas =
        [
            .. bunker.Spots.GroupBy(spot => spot.Direction).OrderBy(direction => direction.Key)
                .Select(direction => direction.ToArray())
                .Select(spots => new BunkerAntenna(spots[random.Next(spots.Length)], BunkerAntennaState.Idle, 0)),
        ];
    }

    /// <summary>The antennas, one per direction.</summary>
    public IReadOnlyList<BunkerAntenna> Antennas => _antennas;

    /// <summary>Number of antennas activated.</summary>
    public int Activations => _antennas.Count(antenna => antenna.State == BunkerAntennaState.Activated);

    /// <summary>Server world time the main door got power; null before.</summary>
    public double? PoweredAt { get; private set; }

    /// <summary>Server world time every player is told that the bunker opens; null until its main door has power.</summary>
    public double? AnnouncedAt => PoweredAt + DoorClasses.BunkerAnnouncementSeconds;

    /// <summary>Server world time the main door opens; null until it has power.</summary>
    public double? OpensAt => AnnouncedAt + _entrance.Entrance.OpenDelaySeconds;

    /// <summary>Whether the bunker is open.</summary>
    public bool Opened { get; private set; }

    /// <summary>
    /// What every player in the raid has been told so far, in order: the direction of an antenna that was activated, or null
    /// for the bunker that is about to open.
    /// </summary>
    public IReadOnlyList<BunkerDirection?> Announcements => _announcements;

    /// <summary>The Hidden Bunker of a raid.</summary>
    /// <param name="bunker">The map's devices, or null on a map without them.</param>
    /// <param name="placements">The map's doors, by index.</param>
    /// <param name="doors">The raid's doors.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <returns>The bunker, or null when the raid has none.</returns>
    /// <exception cref="WorldPreparationException">The door the antennas power is not the bunker's main entrance.</exception>
    public static HiddenBunkerStates? Of(HiddenBunker? bunker, ImmutableArray<DoorPlacement> placements, DoorStates doors, IReadOnlyCollection<string> activeDataLayers, int seed)
    {
        ArgumentNullException.ThrowIfNull(doors);
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        if (bunker is null || !activeDataLayers.Contains(bunker.DataLayer))
        {
            return null;
        }

        BunkerDoors entrance = BunkerDoors.All(placements).FirstOrDefault(door => placements[door.Main].Cell == bunker.Relay.DoorCell && placements[door.Main].Actor == bunker.Relay.Door)
            ?? throw new WorldPreparationException($"The bunker's antennas power {bunker.Relay.Door}, which is not its main entrance");
        return new HiddenBunkerStates(bunker, doors, entrance, seed);
    }

    /// <summary>What an interaction of the antennas is like.</summary>
    /// <param name="role">What it does.</param>
    /// <returns>The interaction.</returns>
    public BunkerInteraction Interaction(BunkerAntennaRole role) => role == BunkerAntennaRole.Request ? _bunker.Request : _bunker.Activation;

    /// <summary>A player starts using an interaction of an antenna; ignored while it is not usable.</summary>
    /// <param name="index">Index of the antenna.</param>
    /// <param name="role">What the interaction does.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press.</param>
    /// <returns>Whether the player holds it now.</returns>
    public bool Hold(int index, BunkerAntennaRole role, long player, double at)
    {
        if (!double.IsFinite(at))
        {
            return false;
        }

        BunkerAntenna antenna = _antennas[index];
        if (antenna.Interaction(role) != CurrentInteractionState.Idle)
        {
            return false;
        }

        _antennas[index] = antenna with { Hold = new BunkerHold(player, at) };
        return true;
    }

    /// <summary>A player lets go of an antenna before the interaction succeeded: it is usable again.</summary>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether the player held one.</returns>
    public bool Release(long player)
    {
        int index = Array.FindIndex(_antennas, antenna => antenna.Hold?.Player == player);
        if (index < 0)
        {
            return false;
        }

        _antennas[index] = _antennas[index] with { Hold = null };
        return true;
    }

    /// <summary>The next requested connection for which no ARCs have been called yet.</summary>
    /// <param name="call">The connection.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeCall(out BunkerCall call) => _calls.TryDequeue(out call);

    /// <summary>Moves the antennas and the main door on to where the time puts them, each change at its exact time.</summary>
    /// <param name="world">Server world time, in seconds.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world) || Opened)
        {
            return;
        }

        for (int index = 0; index < _antennas.Length; index++)
        {
            Advance(index, world);
        }

        if (PoweredAt is null && Activations >= _bunker.Relay.ActivationsRequired)
        {
            PoweredAt = _antennas.Max(antenna => antenna.ChangedAt);
            _doors.PowerEntrance(_entrance.Main);
        }

        if (AnnouncedAt is not { } announced || world < announced)
        {
            return;
        }

        if (!_announcements.Contains(null))
        {
            _announcements.Add(null);
        }

        if (world < OpensAt)
        {
            return;
        }

        Opened = true;
        _doors.UnlockEntrance(_entrance.Main);
    }

    private void Advance(int index, double world)
    {
        BunkerAntenna antenna = _antennas[index];
        if (antenna is { State: BunkerAntennaState.Idle, Hold: { } request } && world >= _bunker.Request.EndsAt(request.PressedAt))
        {
            antenna = new BunkerAntenna(antenna.Spot, BunkerAntennaState.ConnectionRequested, _bunker.Request.EndsAt(request.PressedAt));
            _calls.Enqueue(new BunkerCall(index, request.Player));
        }

        if (antenna.State == BunkerAntennaState.ConnectionRequested && world >= antenna.ChangedAt + _bunker.RequestSeconds)
        {
            antenna = new BunkerAntenna(antenna.Spot, BunkerAntennaState.ConnectionEstablished, antenna.ChangedAt + _bunker.RequestSeconds);
        }

        if (antenna is { State: BunkerAntennaState.ConnectionEstablished, Hold: { } activation } && world >= _bunker.Activation.EndsAt(activation.PressedAt))
        {
            antenna = new BunkerAntenna(antenna.Spot, BunkerAntennaState.Activated, _bunker.Activation.EndsAt(activation.PressedAt));
            _announcements.Add(antenna.Spot.Direction);
        }

        _antennas[index] = antenna;
    }
}
