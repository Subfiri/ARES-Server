using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>A raider who set the ground on fire.</summary>
/// <param name="By">The raider as they were then, who the damage of the fire counts for.</param>
/// <param name="Item">Technical name of the item that did it.</param>
/// <param name="ItemUseId">Identifier of the single thrown or placed item that lit it, or 0 for none.</param>
public sealed record FireStarter(RoundShooter By, string Item, long ItemUseId = 0);

/// <summary>
/// Ground an ARC or a raider set on fire: one actor with flames that appear one after the other and stay where they are. It burns
/// whoever is in a flame every so often.
/// </summary>
/// <param name="number">Its number in the raid, from 0.</param>
/// <param name="arc">The ARC that lit it; null for the fire of a raider.</param>
/// <param name="location">Where the actor is, in world centimetres.</param>
/// <param name="rotation">The rotation of the actor.</param>
/// <param name="litAt">Raid clock at which it was lit.</param>
/// <param name="body">The players' bodies.</param>
public abstract class WorldArcFire(int number, WorldArc? arc, Vector3D location, Rotator rotation, double litAt, ArcTargetBody body)
{
    // Actor ids of the fires: clear of the ARCs (from 0x10000000), the flares (from 0x20000000), the missiles (from 0x30000000)
    // and the arriving ARCs' trails (from 0x38000000).
    private const ulong FirstGuid = 0x3C000000;
    private const ulong GuidStride = 2;

    private const double Still = 1e-6;

    private readonly List<Vector3D> _flames = [];

    /// <summary>Its number in the raid, from 0.</summary>
    public int Number => number;

    /// <summary>The ARC that lit it; null for the fire of a raider.</summary>
    public WorldArc? Arc => arc;

    /// <summary>The raider who lit it and with what; null for the fire of an ARC.</summary>
    public FireStarter? Raider { get; init; }

    /// <summary>The actor.</summary>
    public ulong Guid => FirstGuid + (GuidStride * (ulong)number);

    /// <summary>Where the actor is, in world centimetres.</summary>
    public Vector3D Location => location;

    /// <summary>The rotation of the actor.</summary>
    public Rotator Rotation => rotation;

    /// <summary>Raid clock at which it was lit.</summary>
    public double LitAt => litAt;

    /// <summary>Raid clock at which it is out.</summary>
    public abstract double EndsAt { get; }

    /// <summary>What the actor is to clients.</summary>
    public abstract ArcFireLook Look { get; }

    /// <summary>The burn it sets players on fire with.</summary>
    public abstract BurningEffect Burn { get; }

    /// <summary>What a player's damage log calls it.</summary>
    public abstract string Name { get; }

    /// <summary>Its flames, in world centimetres, in the order they appeared, with those that are out already.</summary>
    public IReadOnlyList<Vector3D> Flames => _flames;

    /// <summary>Radius within which a flame burns, in centimetres.</summary>
    protected abstract double FlameRadius { get; }

    /// <summary>How far above a flame the middle of what it burns is, in centimetres.</summary>
    protected abstract double FlameHeight { get; }

    /// <summary>Whether a client is still to be told of a flame: not once it is out.</summary>
    /// <param name="flame">Index of the flame.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True for one that burns.</returns>
    public abstract bool Shows(int flame, double now);

    /// <summary>What the call that tells clients of a flame carries.</summary>
    /// <param name="flame">Index of the flame.</param>
    /// <returns>The parameters by name.</returns>
    public abstract IReadOnlyDictionary<string, object?> Parameters(int flame);

    /// <summary>Lets the fire burn on and tells who burns in it.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="players">The players, where they stand now.</param>
    /// <returns>Those in a flame when it was time to burn them again, each once.</returns>
    internal abstract IReadOnlyList<ArcGroundFireHit> Advance(double now, IReadOnlyList<ArcSensedPlayer> players);

    /// <summary>Whether a flame can hurt someone.</summary>
    /// <param name="flame">Index of the flame.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True for one that burns and is no longer new.</returns>
    protected abstract bool Hurts(int flame, double now);

    /// <summary>Adds a flame.</summary>
    /// <param name="flame">Where it is, in world centimetres.</param>
    protected void Light(Vector3D flame) => _flames.Add(flame);

    /// <summary>Who is in a flame. ARCs leave downed raiders alone where they do not go on at them, the fire of a raider does not.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="players">The players, where they stand now.</param>
    /// <returns>Each of them once, in the first flame that touches them.</returns>
    protected IReadOnlyList<ArcGroundFireHit> Touched(double now, IReadOnlyList<ArcSensedPlayer> players) =>
        [.. players.Where(player => player.Perceivable || (Raider is not null && player is { Status: PlayerStateStatus.Dbno, Covered: false })).Select(player => Touch(player, now)).OfType<ArcGroundFireHit>()];

    // The first flame that touches a player.
    private ArcGroundFireHit? Touch(ArcSensedPlayer player, double now)
    {
        double low = player.Location.Z + body.Radius;
        double high = player.Location.Z + (2 * body.HalfHeight) - body.Radius;
        int touching = -1;
        for (int flame = 0; flame < _flames.Count && touching < 0; flame++)
        {
            touching = Hurts(flame, now) && ArcRoutes.Distance(Middle(_flames[flame]), Axis(_flames[flame])) <= FlameRadius + body.Radius ? flame : -1;
        }

        if (touching < 0)
        {
            return null;
        }

        (Vector3D middle, Vector3D axis) = (Middle(_flames[touching]), Axis(_flames[touching]));
        double distance = ArcRoutes.Distance(middle, axis);
        Vector3D normal = distance > Still ? new Vector3D((middle.X - axis.X) / distance, (middle.Y - axis.Y) / distance, (middle.Z - axis.Z) / distance) : new Vector3D(0, 0, 1);
        double reach = Math.Min(distance, body.Radius);
        Vector3D impact = new(axis.X + (normal.X * reach), axis.Y + (normal.Y * reach), axis.Z + (normal.Z * reach));
        return new ArcGroundFireHit(this, player.Target, _flames[touching], impact, normal);

        // The point on the axis of the player's capsule nearest to a flame.
        Vector3D Axis(Vector3D flame) => player.Location with { Z = Math.Clamp(Middle(flame).Z, low, Math.Max(low, high)) };
    }

    /// <summary>The middle of what a flame burns.</summary>
    /// <param name="flame">Where the flame is, in world centimetres.</param>
    /// <returns>The place, in world centimetres.</returns>
    protected Vector3D Middle(Vector3D flame) => flame with { Z = flame.Z + FlameHeight };
}
