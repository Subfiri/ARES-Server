using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>
/// Something an ARC threw that is an actor of its own and does harm later: a mine on the ground (<see cref="ArcMineItem"/>),
/// a pod that bursts (<see cref="ArcPodItem"/>) or a seeker that draws a trail (<see cref="ArcSeekerItem"/>). It outlives
/// the ARC.
/// </summary>
/// <param name="number">Its number in the raid, from 0.</param>
/// <param name="arc">The ARC that threw it.</param>
/// <param name="actorPath">Class path of the actor.</param>
/// <param name="since">Raid clock when it came to be.</param>
public abstract class WorldArcHazard(int number, WorldArc arc, string actorPath, double since)
{
    // Dynamic ids, clear of every other family's: one for the actor and one for its component.
    private const ulong FirstGuid = 0x44000000;
    private const ulong GuidStride = 4;

    /// <summary>Its number in the raid, from 0.</summary>
    public int Number { get; } = number;

    /// <summary>The ARC that threw it.</summary>
    public WorldArc Arc { get; } = arc;

    /// <summary>Class path of the actor.</summary>
    public string ActorPath { get; } = actorPath;

    /// <summary>Raid clock when it came to be.</summary>
    public double Since { get; } = since;

    /// <summary>The actor.</summary>
    public ulong Guid => FirstGuid + (GuidStride * (ulong)Number);

    /// <summary>The actor's own component, if it has one clients are told of.</summary>
    public ulong Component => Guid + 2;

    /// <summary>The class whose properties and calls it replicates.</summary>
    public virtual string ActorClass => ClassPaths.WorldItem;

    /// <summary>Where it is, in world centimetres.</summary>
    public abstract Vector3D Location { get; }

    /// <summary>The way it points.</summary>
    public abstract Rotator Rotation { get; }

    /// <summary>Its velocity, in centimetres per second.</summary>
    public virtual Vector3D Velocity => default;

    /// <summary>Whether it is a body clients move by its physics.</summary>
    public abstract bool Flies { get; }

    /// <summary>Raid clock when it was over; null before that.</summary>
    public double? EndedAt { get; private set; }

    /// <summary>What ended it, which clients show; null when it was just gone.</summary>
    public ulong? EndReason { get; private set; }

    /// <summary>It is over.</summary>
    /// <param name="now">Raid clock.</param>
    /// <param name="reason">What clients are told ended it (<see cref="ArcGrenades"/>); null for nothing.</param>
    internal void End(double now, ulong? reason) => (EndedAt, EndReason) = (now, reason);

    /// <summary>The turn of something that lies on a surface: its up is the surface's normal.</summary>
    /// <param name="normal">The normal, of unit length.</param>
    /// <returns>The turn.</returns>
    internal static Rotator Upright(Double3 normal) => Movement.ArcHoverMath.ToRotator(Movement.ArcHoverMath.FindBetween(Movement.ArcHoverMath.Up, normal));

    /// <summary>The turn of something that points the way it flies.</summary>
    /// <param name="velocity">Its velocity.</param>
    /// <returns>The turn, without roll.</returns>
    internal static Rotator Along(Vector3D velocity) => new(
        Math.Atan2(velocity.Z, double.Hypot(velocity.X, velocity.Y)) * 180 / Math.PI,
        Math.Atan2(velocity.Y, velocity.X) * 180 / Math.PI,
        0);
}
