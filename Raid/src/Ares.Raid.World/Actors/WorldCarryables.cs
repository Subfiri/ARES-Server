using System.Globalization;
using Ares.Common.Game.Players;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>An object of the raid that raiders can carry.</summary>
/// <param name="Index">Index in <see cref="WorldCarryables.All"/>.</param>
/// <param name="Definition">Its class.</param>
/// <param name="Location">Where the actor is; in a raider's hands, where they hold it.</param>
/// <param name="Rotation">The actor's rotation.</param>
public sealed record WorldCarryable(int Index, CarryableDefinition Definition, Vector3D Location, Rotator Rotation)
{
    /// <summary>User id of the raider who has it in their hands, or null.</summary>
    public long? Carrier { get; init; }

    /// <summary>The object flies or falls now: its place and speed change until it comes to rest.</summary>
    public bool Falling { get; init; }

    /// <summary>Velocity while it falls, in cm/s.</summary>
    public Vector3D Velocity { get; init; }

    /// <summary>
    /// Changes since the raid placed it: into and out of hands, moved by the raid, come to rest, gone. Clients that have an older
    /// revision get the object again. Where it is while it falls or is carried is no change.
    /// </summary>
    public int Revision { get; init; }

    /// <summary>The object is gone: a device took it. Every client that has it destroys it.</summary>
    public bool Destroyed { get; init; }
}

/// <summary>What a raider has in their hands.</summary>
/// <param name="Object">Index of the object, or null for empty hands.</param>
/// <param name="Changes">How many times the raider picked an object up or began to put one down: the number their calls carry.</param>
/// <param name="LetsGoAt">Raid world time the object they are putting down leaves their hands, or null when they are not.</param>
public readonly record struct CarryingHands(int? Object, int Changes, double? LetsGoAt)
{
    /// <summary>Whether the raider is putting the object down.</summary>
    public bool Dropping => LetsGoAt is not null;
}

/// <summary>
/// The objects of a raid that raiders carry in their hands, one at a time: where they lie, who has them, and how they fly
/// when let go. Devices ask it what a raider holds and take it. An object lies there for the whole raid unless a device
/// takes it.
/// </summary>
public sealed class WorldCarryables
{
    // Most fall steps one advance simulates per object (a quarter second): a late tick catches up over the next ones.
    private const int MostFallSteps = 15;

    private readonly CarryingRules _rules;
    private readonly CollisionWorld? _collision;
    private readonly List<WorldCarryable> _objects = [];
    private readonly List<string> _events = [];

    // The objects that fly or fall now, by index, with the raid world time they were let go.
    private readonly Dictionary<int, (PickupFall Fall, double Since)> _falls = [];

    // What the raiders who ever carried something have in their hands, by user id.
    private readonly Dictionary<long, CarryingHands> _hands = [];

    /// <summary>Creates the raid's empty set of objects.</summary>
    /// <param name="definitions">The classes of objects the game has.</param>
    /// <param name="rules">The operator's rules.</param>
    /// <param name="collision">What objects fall on; without it they land at the height of the feet of whoever lets go of them.</param>
    public WorldCarryables(IEnumerable<CarryableDefinition> definitions, CarryingRules rules, CollisionWorld? collision)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        Definitions = definitions.ToDictionary(definition => definition.Class, StringComparer.OrdinalIgnoreCase);
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _collision = collision;
    }

    /// <summary>The classes of objects, by path.</summary>
    public IReadOnlyDictionary<string, CarryableDefinition> Definitions { get; }

    /// <summary>Every object of the raid, also those a device took, by index.</summary>
    public IReadOnlyList<WorldCarryable> All => _objects;

    /// <summary>What happened to the objects, oldest first, one line each.</summary>
    public IReadOnlyList<string> Events => _events;

    /// <summary>Where a raider who carries something stands and looks; null once their character is not there any more.</summary>
    public required Func<long, CarryRelease?> Carrier { get; init; }

    /// <summary>What a raider has in their hands.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <returns>The hands; empty ones for a raider who never carried anything.</returns>
    public CarryingHands Hands(long player) => _hands.GetValueOrDefault(player);

    /// <summary>The object a raider holds, if it has a tag or one below it: what a device asks before it takes the object.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="tag">Name of the tag.</param>
    /// <returns>The object; null for empty hands, another kind of object and one that is being put down.</returns>
    public WorldCarryable? HeldBy(long player, string tag) =>
        Hands(player) is { Object: { } index, Dropping: false } && _objects[index].Definition.Has(tag) ? _objects[index] : null;

    /// <summary>Puts a new object into the raid.</summary>
    /// <param name="carryableClass">Path of its class.</param>
    /// <param name="location">Where it is.</param>
    /// <param name="rotation">Its rotation.</param>
    /// <param name="velocity">Its velocity, in cm/s: with one it flies and falls, without one it stays where it is.</param>
    /// <param name="worldSeconds">Raid world time.</param>
    /// <returns>The object, or null when the game data has no such class.</returns>
    public WorldCarryable? Place(string carryableClass, Vector3D location, Rotator rotation, Vector3D velocity, double worldSeconds)
    {
        ArgumentNullException.ThrowIfNull(carryableClass);
        if (!double.IsFinite(worldSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(worldSeconds), worldSeconds, "Raid world time must be finite.");
        }

        if (Definitions.GetValueOrDefault(carryableClass) is not { } definition)
        {
            _events.Add($"place {carryableClass} ignored: the game data has no such object");
            return null;
        }

        _objects.Add(new WorldCarryable(_objects.Count, definition, location, rotation));
        if (velocity != default)
        {
            Fly(_objects.Count - 1, new PickupRelease(location, 0, rotation.Yaw), location, velocity, worldSeconds);
        }

        _events.Add($"place {Describe(_objects[^1])}");
        return _objects[^1];
    }

    /// <summary>A raider takes an object into their empty hands; the first one to reach it gets it.</summary>
    /// <param name="index">Index of the object.</param>
    /// <param name="player">User id of the raider.</param>
    /// <returns>Whether they have it now.</returns>
    public bool PickUp(int index, long player)
    {
        WorldCarryable carryable = _objects[index];
        CarryingHands hands = Hands(player);
        if (carryable is not { Carrier: null, Destroyed: false } || hands.Object is not null)
        {
            _events.Add($"pickup #{index} by {player} ignored: {(hands.Object is null ? "taken" : "hands full")}");
            return false;
        }

        _falls.Remove(index);
        _objects[index] = carryable with { Carrier = player, Falling = false, Velocity = default, Revision = carryable.Revision + 1 };
        _hands[player] = new CarryingHands(index, hands.Changes + 1, null);
        _events.Add($"pickup {Describe(carryable)} by {player}");
        return true;
    }

    /// <summary>A raider begins to put down what they carry, or has to: it leaves their hands <see cref="CarryingRules.LettingGoSeconds"/> later.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="worldSeconds">Raid world time.</param>
    /// <returns>Whether they carried something and were not putting it down yet.</returns>
    public bool PutDown(long player, double worldSeconds)
    {
        if (!double.IsFinite(worldSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(worldSeconds), worldSeconds, "Raid world time must be finite.");
        }

        if (Hands(player) is not { Object: not null, Dropping: false } hands)
        {
            return false;
        }

        _hands[player] = hands with { Changes = hands.Changes + 1, LetsGoAt = worldSeconds + _rules.LettingGoSeconds };
        return true;
    }

    /// <summary>
    /// What a raider carries leaves their hands at once: they died or left the raid. It falls from where they held it.
    /// </summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="worldSeconds">Raid world time.</param>
    /// <returns>The object, or null for empty hands.</returns>
    public WorldCarryable? LetGo(long player, double worldSeconds)
    {
        if (!double.IsFinite(worldSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(worldSeconds), worldSeconds, "Raid world time must be finite.");
        }

        if (Empty(player) is not { } index)
        {
            return null;
        }

        WorldCarryable carryable = _objects[index];

        // Without a character any more, it falls from where the object was last.
        CarryRelease release = Carrier(player) ?? new CarryRelease(new PickupRelease(carryable.Location, 0, carryable.Rotation.Yaw), 0, default, false);
        Fly(index, release.Body, Carrier(player) is null ? carryable.Location : release.Hands, release.Throw, worldSeconds);
        _events.Add($"drop {Describe(_objects[index])} by {player}");
        return _objects[index];
    }

    /// <summary>A device takes the object a raider holds: it leaves their hands and the raid.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="tag">Name of a tag the device accepts (see <see cref="HeldBy"/>).</param>
    /// <returns>The object, or null when the raider holds none the device accepts.</returns>
    public WorldCarryable? Take(long player, string tag)
    {
        if (HeldBy(player, tag) is not { } held)
        {
            return null;
        }

        Empty(player);
        _objects[held.Index] = held with { Carrier = null, Destroyed = true, Revision = held.Revision + 1 };
        _events.Add($"take {Describe(held)} from {player}");
        return _objects[held.Index];
    }

    /// <summary>Moves the objects to where they are at a time: with their carriers, out of hands that let go, and through the air.</summary>
    /// <param name="worldSeconds">Raid world time.</param>
    public void Advance(double worldSeconds)
    {
        if (!double.IsFinite(worldSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(worldSeconds), worldSeconds, "Raid world time must be finite.");
        }

        foreach ((long player, CarryingHands hands) in _hands)
        {
            if (hands.Object is { } index && Carrier(player) is { } carrier)
            {
                _objects[index] = _objects[index] with { Location = carrier.Hands, Rotation = new Rotator(0, carrier.Body.Yaw, 0) };
            }
        }

        foreach (long player in _hands.Where(entry => entry.Value.LetsGoAt <= worldSeconds).Select(entry => entry.Key).ToArray())
        {
            LetGo(player, worldSeconds);
        }

        foreach ((int index, (PickupFall fall, double since)) in _falls.ToArray())
        {
            WorldCarryable carryable = _objects[index];
            fall.Advance(worldSeconds - since, MostFallSteps);
            _objects[index] = carryable with
            {
                Location = fall.Location,
                Rotation = fall.Rotation,
                Falling = !fall.Resting,
                Velocity = fall.Velocity,
                Revision = fall.Resting ? carryable.Revision + 1 : carryable.Revision,
            };
            if (!fall.Resting)
            {
                continue;
            }

            _falls.Remove(index);
            _events.Add($"rest {Describe(_objects[index])}");
        }
    }

    /// <summary>
    /// Makes the objects fall that lay on or against placed bodies that are gone, those nobody ever touched included. One that
    /// something else holds comes to rest where it is.
    /// </summary>
    /// <param name="gone">The bodies (<see cref="DoorCollision.TakeGone"/>).</param>
    /// <param name="worldSeconds">Raid world time.</param>
    public void DropFrom(IReadOnlyList<int> gone, double worldSeconds)
    {
        ArgumentNullException.ThrowIfNull(gone);
        if (!double.IsFinite(worldSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(worldSeconds), worldSeconds, "Raid world time must be finite.");
        }

        if (_collision is null)
        {
            return;
        }

        for (int index = 0; index < _objects.Count; index++)
        {
            WorldCarryable carryable = _objects[index];
            if (carryable is not { Carrier: null, Destroyed: false, Falling: false }
                || PickupFall.From(_collision, carryable.Definition.Body, carryable.Location, carryable.Rotation, gone, 0) is not { } fall)
            {
                continue;
            }

            Fly(index, fall, worldSeconds);
            _events.Add($"fall {Describe(carryable)}");
        }
    }

    /// <summary>The objects a player at a location gets.</summary>
    /// <param name="location">The player's location.</param>
    /// <returns>The objects, nearest first.</returns>
    public IReadOnlyList<WorldCarryable> Relevant(Vector3D location) =>
        [.. _objects.Where(carryable => !carryable.Destroyed && Distance(carryable.Location, location) <= _rules.CullDistance)
            .OrderBy(carryable => Distance(carryable.Location, location)).ThenBy(carryable => carryable.Index)];

    // Empties a raider's hands; the index of what was in them.
    private int? Empty(long player)
    {
        CarryingHands hands = Hands(player);
        if (hands.Object is not null)
        {
            _hands[player] = new CarryingHands(null, hands.Changes, null);
        }

        return hands.Object;
    }

    private void Fly(int index, PickupRelease release, Vector3D from, Vector3D velocity, double worldSeconds) =>
        Fly(index, PickupFall.Throw(_collision, _objects[index].Definition.Body, release, from, velocity), worldSeconds);

    private void Fly(int index, PickupFall fall, double worldSeconds)
    {
        WorldCarryable carryable = _objects[index];
        _falls[index] = (fall, worldSeconds);
        _objects[index] = carryable with
        {
            Carrier = null,
            Location = fall.Location,
            Rotation = fall.Rotation,
            Falling = true,
            Velocity = fall.Velocity,
            Revision = carryable.Revision + 1,
        };
    }

    private static string Describe(WorldCarryable carryable) => string.Create(CultureInfo.InvariantCulture,
        $"#{carryable.Index} {carryable.Definition.Class[(carryable.Definition.Class.LastIndexOf('.') + 1)..]} at ({carryable.Location.X:0},{carryable.Location.Y:0},{carryable.Location.Z:0})");

    private static double Distance(Vector3D a, Vector3D b) => (Double3.From(a) - Double3.From(b)).Length();
}
