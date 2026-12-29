using System.Globalization;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Actors;

/// <summary>What a reported bullet hit landed on.</summary>
public enum BulletHitTarget
{
    /// <summary>One of the raid's ARCs.</summary>
    Arc,

    /// <summary>Another player's character.</summary>
    Player,

    /// <summary>Anything else the client and server both know: map geometry, a static actor or another known actor.</summary>
    World,

    /// <summary>A spawned actor the server does not know for this player.</summary>
    Unresolved,
}

/// <summary>A bullet hit a player's client reported for one of its own bullets.</summary>
/// <param name="Shooter">The shooting player's id.</param>
/// <param name="Function">The client call that reported it (a <c>Server_HandleClient…</c> function name).</param>
/// <param name="BulletId">The client's bullet id.</param>
/// <param name="Target">What the hit landed on.</param>
/// <param name="Actor">The hit actor's network id; 0 for none.</param>
/// <param name="Arc">The hit ARC, when <paramref name="Target"/> is <see cref="BulletHitTarget.Arc"/>.</param>
/// <param name="Hit">The hit as the client traced it (impact point and normal, trace start and end, component, bone).</param>
/// <param name="RangeLeft">Range the bullet had left, in centimetres.</param>
/// <param name="ActorLocation">Where the client saw the hit actor at the hit, in centimetres, when it said so.</param>
/// <param name="At">Raid clock at which the hit was accepted, in seconds.</param>
/// <param name="Victim">The hit player's user id when <paramref name="Target"/> is <see cref="BulletHitTarget.Player"/>; 0 otherwise.</param>
public sealed record BulletHit(
    long Shooter,
    string Function,
    int BulletId,
    BulletHitTarget Target,
    ulong Actor,
    WorldArc? Arc,
    HitResult Hit,
    float RangeLeft,
    Vector3D? ActorLocation,
    double At,
    long Victim = 0)
{
    /// <summary>The shot the bullet comes from, with the damage it deals here; null for a hit that deals none.</summary>
    public FiredShot? Shot { get; init; }

    /// <summary>Whether the hit actor is a wall of ice (<see cref="IceBlockerCatalog"/>) or a barricade, which no bullet goes through.</summary>
    public bool OnWall { get; init; }

    /// <summary>Name of the hit component: its path inside its outer when the client named it by path, else its id.</summary>
    public string Component => Hit.Component.ByPath ? Hit.Component.Path ?? "" : $"0x{Hit.Component.Guid:x}";

    /// <summary>Where the bullet hit, in centimetres.</summary>
    public Vector3D ImpactPoint => Hit.ImpactPoint;

    /// <summary>Where the bullet's trace started, in centimetres.</summary>
    public Vector3D TraceStart => Hit.TraceStart;

    /// <summary>Where the bullet's trace was to end, in centimetres.</summary>
    public Vector3D TraceEnd => Hit.TraceEnd;
}

/// <summary>Receives the raid's accepted bullet hits.</summary>
public interface IBulletHitSink
{
    /// <summary>A hit was accepted. Called on the raid's network thread, while the reporting packet is committed.</summary>
    /// <param name="hit">The hit.</param>
    void Hit(BulletHit hit);
}

/// <summary>
/// The bullet hits the raid's players reported: each accepted hit is passed to <see cref="Sink"/> and described in
/// <see cref="Events"/>; the raw content of the first <see cref="RawPayloadLimit"/> bullet proxy calls is kept in
/// <see cref="RawPayloads"/> for checking the format.
/// </summary>
public sealed class BulletHits
{
    /// <summary>Bullet proxy calls whose raw content is kept.</summary>
    public const int RawPayloadLimit = 20;

    private readonly List<string> _rawPayloads = [];

    /// <summary>Where accepted hits go; null to only record them.</summary>
    public IBulletHitSink? Sink { get; set; }

    /// <summary>Accepted hits and undecoded calls to log, one line each.</summary>
    public EventLog<string> Events { get; } = [];

    /// <summary>Raw bullet proxy calls, oldest first, as player function bits:hex.</summary>
    public IReadOnlyList<string> RawPayloads => _rawPayloads;

    internal void Add(BulletHit hit)
    {
        Events.Add(Describe(hit));
        Sink?.Hit(hit);
    }

    internal void AddNote(string note) => Events.Add(note);

    internal void AddRaw(string entry)
    {
        if (_rawPayloads.Count < RawPayloadLimit)
        {
            _rawPayloads.Add(entry);
        }
    }

    private static string Describe(BulletHit hit)
    {
        string target = hit.Target switch
        {
            BulletHitTarget.Arc => $"arc #{hit.Arc!.Index} {hit.Arc.Class.Name}",
            BulletHitTarget.Player => $"player {hit.Victim}",
            BulletHitTarget.World => "world",
            _ => "unresolved",
        };
        return string.Create(CultureInfo.InvariantCulture,
            $"{hit.Shooter} {hit.Function} bullet {hit.BulletId}: {target} 0x{hit.Actor:x} {hit.Component} bone {hit.Hit.BoneName.FullName} "
            + $"at {Describe(hit.Hit.ImpactPoint)} from {Describe(hit.Hit.TraceStart)} range {hit.RangeLeft:0}");
    }

    private static string Describe(Vector3D location) => string.Create(CultureInfo.InvariantCulture, $"({location.X:0},{location.Y:0},{location.Z:0})");
}
