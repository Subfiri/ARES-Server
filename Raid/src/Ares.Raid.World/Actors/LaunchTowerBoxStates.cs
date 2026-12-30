using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A raider who turns on the box of a launch tower.</summary>
/// <param name="Player">User id of the raider.</param>
/// <param name="StartsAt">Server world time their hold starts.</param>
/// <param name="EndsAt">Server world time it succeeds.</param>
public readonly record struct TowerBoxHold(long Player, double StartsAt, double EndsAt);

/// <summary>The box of a launch tower as all clients see it.</summary>
/// <param name="Loot">What it is doing.</param>
/// <param name="ChangedAt">Server world time that changed; 0 at the start.</param>
/// <param name="Hold">Who turns it on now, or null.</param>
/// <param name="Container">What is inside.</param>
public readonly record struct TowerBoxView(LootActivityState Loot, double ChangedAt, TowerBoxHold? Hold, SharedContainerState Container)
{
    /// <summary>Whether raiders can search it.</summary>
    public bool Open => Loot >= LootActivityState.Unlocked;

    /// <summary>State of the interaction that turns it on: it works once.</summary>
    public CurrentInteractionState Unlock => Loot >= LootActivityState.PostUnlockingWait ? CurrentInteractionState.SuccessDisabled
        : Hold is null ? CurrentInteractionState.Idle
        : CurrentInteractionState.Ongoing;
}

/// <summary>A raider turned a box on.</summary>
/// <param name="Box">Index of the box.</param>
/// <param name="Player">User id of the raider.</param>
public readonly record struct TowerBoxCall(int Box, long Player);

/// <summary>
/// The boxes on the launch towers of one raid, shared by its connections. A raider holds a box to turn it on, once. It calls
/// ARCs, and after its wait it opens for everyone.
/// </summary>
public sealed class LaunchTowerBoxStates
{
    // Keeps what is drawn here apart from the raid's other draws.
    private const int Salt = 0x546F7772;

    private readonly Box[] _boxes;
    private readonly Queue<TowerBoxCall> _calls = [];

    private LaunchTowerBoxStates(LaunchTowerBoxes design, int seed, Func<BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        Design = design;
        Random random = new(seed ^ Salt);
        _boxes = [.. design.Spots.Select(spot => new Box(fill(design.Container, spot.Location, random)))];
    }

    /// <summary>What the map says about the boxes.</summary>
    public LaunchTowerBoxes Design { get; }

    /// <summary>Number of boxes.</summary>
    public int Count => _boxes.Length;

    /// <summary>The boxes of a raid.</summary>
    /// <param name="boxes">Those of the map, or null when its data has none.</param>
    /// <param name="generators">Whether the raid has the towers' generators: the boxes come with them.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="fill">Draws what is in a box at a place.</param>
    /// <returns>The boxes, or null in a raid without any.</returns>
    public static LaunchTowerBoxStates? Of(LaunchTowerBoxes? boxes, bool generators, int seed, Func<BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        return boxes is not null && generators ? new LaunchTowerBoxStates(boxes, seed, fill) : null;
    }

    /// <summary>A box as it is now.</summary>
    /// <param name="box">Box index.</param>
    /// <returns>The box.</returns>
    public TowerBoxView Get(int box) => new(_boxes[box].Loot, _boxes[box].ChangedAt, _boxes[box].Hold, _boxes[box].Container.State);

    /// <summary>What is in a box.</summary>
    /// <param name="box">Box index.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(int box) => _boxes[box].Container.Items;

    /// <summary>A raider starts to turn on a box that nobody has turned on yet or is turning on.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time of the press.</param>
    /// <returns>False when they can't.</returns>
    public bool TryUnlock(int box, long player, double world)
    {
        if (!double.IsFinite(world) || Get(box).Unlock != CurrentInteractionState.Idle)
        {
            return false;
        }

        TowerBoxHold hold = new(player, Design.Unlock.HoldStartsAt(world), Design.Unlock.EndsAt(world));
        _boxes[box].Hold = hold;
        Change(box, LootActivityState.Unlocking, hold.StartsAt);
        return true;
    }

    /// <summary>Whether a raider is turning a box on.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <returns>True until they are through or let go.</returns>
    public bool Unlocks(int box, long player) => _boxes[box].Hold?.Player == player;

    /// <summary>A raider starts to search an open box nobody else is at.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <returns>False when they can't.</returns>
    public bool TrySearch(int box, long player, double holdStartsAt, double volume) =>
        double.IsFinite(holdStartsAt) && double.IsFinite(volume) && Get(box).Open && _boxes[box].Container.TrySearch(player, holdStartsAt, volume);

    /// <summary>Whether a raider is at an open box.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <returns>True while they are.</returns>
    public bool Searches(int box, long player) => _boxes[box].Container.State.Player == player;

    /// <summary>The raider who is at a box looks inside.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="world">Server world time.</param>
    public void LookInside(int box, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        _boxes[box].Container.LookInside(world);
        if (_boxes[box].Loot != LootActivityState.LootOpened)
        {
            Change(box, LootActivityState.LootOpened, world);
        }
    }

    /// <summary>Keeps what a raider left in a box.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="items">Its slots.</param>
    public void Store(int box, IReadOnlyList<ContainerItem?> items) => _boxes[box].Container.Store(items);

    /// <summary>Sets the sound a box makes while someone is at it.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(int box, ItemContainerSoundState sound) => _boxes[box].Container.SetSound(sound);

    /// <summary>A raider stops searching a box.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="player">User id of the raider.</param>
    public void Release(int box, long player) => _boxes[box].Container.Release(player);

    /// <summary>A raider lets go of every box they are at. One they were turning on is as it was before.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void ReleaseAll(long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int box = 0; box < _boxes.Length; box++)
        {
            Release(box, player);
            if (!Unlocks(box, player))
            {
                continue;
            }

            _boxes[box].Hold = null;
            Change(box, LootActivityState.Idle, world);
        }
    }

    /// <summary>Moves the boxes on to where the time puts them, each change at its exact time.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int box = 0; box < _boxes.Length; box++)
        {
            if (_boxes[box].Hold is { } hold && world >= hold.EndsAt)
            {
                _boxes[box].Hold = null;
                Change(box, LootActivityState.PostUnlockingWait, hold.EndsAt);
                _calls.Enqueue(new TowerBoxCall(box, hold.Player));
            }

            if (_boxes[box] is { Loot: LootActivityState.PostUnlockingWait, ChangedAt: var since } && world >= since + Design.WaitSeconds)
            {
                Change(box, LootActivityState.Unlocked, since + Design.WaitSeconds);
            }
        }
    }

    /// <summary>Takes the oldest box that was turned on and that nobody took yet.</summary>
    /// <param name="call">The box and the raider.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeCall(out TowerBoxCall call) => _calls.TryDequeue(out call);

    private void Change(int box, LootActivityState loot, double at) => (_boxes[box].Loot, _boxes[box].ChangedAt) = (loot, at);

    private sealed class Box(IReadOnlyList<ContainerItem?> items)
    {
        public LootActivityState Loot { get; set; } = LootActivityState.Idle;

        public double ChangedAt { get; set; }

        public TowerBoxHold? Hold { get; set; }

        public SharedContainer Container { get; } = new(items);
    }
}
