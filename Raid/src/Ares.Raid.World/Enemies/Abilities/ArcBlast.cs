using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>An ARC a blast may reach, as the ball around its middle, or as the shapes of its parts where they are known (<see cref="Hull"/>).</summary>
/// <param name="Index">Index in <see cref="WorldArcs.All"/>.</param>
/// <param name="Centre">Its middle, in world centimetres.</param>
/// <param name="Radius">Radius of the ball, in centimetres.</param>
public readonly record struct ArcBlastBody(int Index, Vector3D Centre, double Radius)
{
    /// <summary>Its velocity, in centimetres per second.</summary>
    public Vector3D Velocity { get; init; }

    /// <summary>The shapes of its parts, which stand in for the ball; null for one whose shapes are not known.</summary>
    internal ArcHull? Hull { get; init; }
}

/// <summary>A player a blast hits.</summary>
/// <param name="Target">The character's <see cref="ArcAiState.TargetComponentName"/> component (see <see cref="ArcSensedPlayer"/>).</param>
/// <param name="Share">The share of the blast's damage the player takes.</param>
/// <param name="Hit">The hit.</param>
/// <param name="Direction">From the blast to the middle of the character (unit); zero when it is right there.</param>
public sealed record ArcBlastPlayerHit(ulong Target, double Share, PlayerHit Hit, Vector3D Direction)
{
    /// <summary>How the blast pushes them.</summary>
    public Push Push { get; init; } = Push.None;
}

/// <summary>An ARC a blast hits.</summary>
/// <param name="Index">Index in <see cref="WorldArcs.All"/>.</param>
/// <param name="Share">The share of the blast's damage it takes as a whole (see <see cref="ArcExplosionRules.Spread"/>).</param>
/// <param name="Direction">From the blast to the ARC's middle (unit); zero when it is right there.</param>
public sealed record ArcBlastArcHit(int Index, double Share, Vector3D Direction);

/// <summary>Whom a blast hits.</summary>
/// <param name="Players">The players, up or downed.</param>
/// <param name="Arcs">The ARCs.</param>
public sealed record ArcBlastHits(IReadOnlyList<ArcBlastPlayerHit> Players, IReadOnlyList<ArcBlastArcHit> Arcs)
{
    /// <summary>How many ARCs its sphere touches, with those the world stands in front of.</summary>
    public int Touched { get; init; } = Arcs.Count;
}

/// <summary>A player a wave without damage reaches.</summary>
/// <param name="Target">The character's <see cref="ArcAiState.TargetComponentName"/> component (see <see cref="ArcSensedPlayer"/>).</param>
/// <param name="Way">From the wave's middle to that of the character, in centimetres.</param>
public readonly record struct ReachedPlayer(ulong Target, Vector3D Way);

/// <summary>An ARC a wave without damage reaches.</summary>
/// <param name="Index">Index in <see cref="WorldArcs.All"/>.</param>
/// <param name="Way">From the wave's middle to that of the ARC, in centimetres.</param>
public readonly record struct ReachedArc(int Index, Vector3D Way);

/// <summary>Whom a wave without damage reaches.</summary>
/// <param name="Players">The players, up or downed.</param>
/// <param name="Arcs">The ARCs.</param>
public sealed record BlastReach(IReadOnlyList<ReachedPlayer> Players, IReadOnlyList<ReachedArc> Arcs);

/// <summary>
/// Works out whom an explosion reaches in one raid's world, and whom a ball runs into, and changes nothing. The blast is a sphere: it reaches a player
/// or an ARC whose body the sphere touches, unless the world's collision stands between it and every point of the body it
/// looks at. A player takes the share for the distance to the middle of the body, an ARC the one for the distance to its
/// surface. A blast that starts from a ball (<see cref="BlastSource"/>) reaches a player who is only half covered with
/// less, and so does one that goes by how much of them is exposed (<see cref="BlastArea.ByExposure"/>), which nothing
/// shields an ARC from.
/// </summary>
/// <param name="collision">The raid's collision; without, nothing shields from a blast.</param>
/// <param name="standing">The capsule of a standing character.</param>
public sealed class ArcBlast(CollisionWorld? collision, PlayerStartCapsule standing)
{
    // The points of a body a blast looks at besides its middle, as shares of the body's size: to the side as seen from the
    // blast, away from the blast, and up. Right above or below the blast it looks at others.
    private static readonly Double3[] s_points = [new(0, 0, 0.8), new(0.7, 0, 0.4), new(-0.7, 0, 0.4), new(0.7, 0, -0.65), new(-0.7, 0, -0.65)];
    private static readonly Double3[] s_steepPoints = [new(0, -0.5, 0.8), new(0, 0.5, -0.8), new(0.7, 0, 0), new(-0.7, 0, 0)];

    // From this many degrees up or down on, a body counts as right above or below the blast.
    private const double SteepDegrees = 70;

    // The share of a body's radius the lines from a blast that starts from a ball go to.
    private const double LooksWithin = 0.92;

    // How far past a point on a part the line to it goes on, in centimetres.
    private const double PastPoint = 5;

    /// <summary>Whom an explosion hits.</summary>
    /// <param name="explosion">The explosion.</param>
    /// <param name="origin">Where it goes off, in world centimetres.</param>
    /// <param name="players">The players in the raid; it spares the dead.</param>
    /// <param name="arcs">The other ARCs in the raid that are no wrecks.</param>
    /// <returns>The players and ARCs that take damage, in the order given.</returns>
    public ArcBlastHits Resolve(ArcExplosion explosion, Vector3D origin, IEnumerable<ArcSensedPlayer> players, IEnumerable<ArcBlastBody> arcs)
    {
        ArgumentNullException.ThrowIfNull(explosion);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(arcs);
        Double3 from = Double3.From(origin);
        Double3 sight = from + (ArcHoverMath.Up * explosion.RaisedBy);
        List<ArcBlastPlayerHit> playerHits = [];
        foreach (ArcSensedPlayer player in players.Where(player => player.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno))
        {
            double halfHeight = HalfHeight(player);
            Double3 centre = Double3.From(player.Location) + new Double3(0, 0, halfHeight);
            double share = ArcExplosionRules.Share(explosion.Area, Nearest(from, centre, standing.Radius, halfHeight), (centre - from).Length());
            double exposed = 1;
            if (share > 0 && explosion.Area.Occluded)
            {
                exposed = explosion.Area.Source is { } source
                    ? Uncovered(from, source, centre, standing.Radius, halfHeight)
                    : explosion.Area.ByExposure ? Exposed(from, centre, standing.Radius, halfHeight)
                    : Reaches(sight, centre, standing.Radius, halfHeight, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex) ? 1 : 0;
                share *= exposed;
            }

            if (ArcExplosionRules.PlayerHit(explosion, share) is { } hit)
            {
                playerHits.Add(new ArcBlastPlayerHit(player.Target, share, hit, Direction(from, centre)) { Push = PushOf(explosion, from, centre, exposed) });
            }
        }

        ArcBlastBody[] touched = [.. arcs.Where(arc => Near(from, from, arc, explosion.Area.Radius, throughWalls: true) is not null)];
        return new ArcBlastHits(playerHits, [.. touched.Select(arc => ArcHit(explosion, from, arc)).OfType<ArcBlastArcHit>()]) { Touched = touched.Length };
    }

    // How a blast pushes a player it reaches. One that goes by how much of them is exposed counts them further away the less
    // it is.
    private static Push PushOf(ArcExplosion explosion, Double3 from, Double3 centre, double exposed)
    {
        if (explosion.Push is not { } push)
        {
            return Push.None;
        }

        Double3 way = centre - from;
        double distance = push.Level ? double.Hypot(way.X, way.Y) : way.Length();
        return new Push(push.At(distance * (explosion.Area.ByExposure ? 2 - exposed : 1)), way.ToVector3D());
    }

    // What the blast does to another ARC, or null when it does not reach it.
    private ArcBlastArcHit? ArcHit(ArcExplosion explosion, Double3 from, ArcBlastBody arc)
    {
        bool covered = explosion.Area is { Occluded: true, ByExposure: false };
        if (Near(from, from + (ArcHoverMath.Up * explosion.RaisedBy), arc, explosion.Area.Radius, !covered) is not { } nearest)
        {
            return null;
        }

        double share = ArcExplosionRules.Share(explosion.Area, nearest, nearest);
        return share > 0 ? new ArcBlastArcHit(arc.Index, share, Direction(from, Double3.From(arc.Centre))) : null;
    }

    // How far an ARC is from a blast; null for one out of its reach or behind the world.
    private double? Near(Double3 from, Double3 sight, ArcBlastBody arc, double radius, bool throughWalls)
    {
        if (arc.Hull is not { } hull)
        {
            Double3 centre = Double3.From(arc.Centre);
            double nearest = Nearest(from, centre, arc.Radius, arc.Radius);
            return nearest <= radius && (throughWalls || Reaches(sight, centre, arc.Radius, arc.Radius, ArcExplosionDefaults.PartOcclusionTraceChannel, CollisionComplexity.Simple))
                ? nearest
                : null;
        }

        IReadOnlyList<ArcHullPart> parts = hull.Within(from, radius);
        return parts.Count > 0
            && (throughWalls || collision is null || parts.Any(part => Clear(sight, part.Point, ArcExplosionDefaults.PartOcclusionTraceChannel, CollisionComplexity.Simple)))
                ? parts.Min(part => part.Distance)
                : null;
    }

    /// <summary>
    /// The shares the parts of an ARC take of a blast: it sends lines to points on the parts its sphere touches, more to the
    /// nearer ones, and what a line meets first takes it. So a part shields those behind it, and the world shields them all.
    /// </summary>
    /// <param name="explosion">The explosion.</param>
    /// <param name="origin">Where it goes off, in world centimetres.</param>
    /// <param name="hull">The shapes of the ARC's parts.</param>
    /// <param name="parts">How many parts the ARC has.</param>
    /// <param name="arcs">How many ARCs the blast touches (<see cref="ArcBlastHits.Touched"/>), which share its lines.</param>
    /// <returns>The share each part takes, by part id; all 0 when the world stands in front of every one.</returns>
    internal IReadOnlyList<double> PartShares(ArcExplosion explosion, Vector3D origin, ArcHull hull, int parts, int arcs)
    {
        Double3 from = Double3.From(origin);
        Double3 sight = from + (ArcHoverMath.Up * explosion.RaisedBy);
        ArcHullPart[] near = [.. hull.Within(from, explosion.Area.Radius).OrderBy(part => part.Distance).ThenBy(part => part.PartId)];
        int lines = ArcExplosionRules.LinesTo(arcs);
        Dictionary<int, ArcBlastedPart> reached = [];
        (int drawn, int met) = (0, 0);
        for (int place = 0; place < Math.Min(near.Length, lines); place++)
        {
            int own = (lines / near.Length) + (place < lines % near.Length ? 1 : 0);
            Double3[] points = [.. hull.Surface(near[place].PartId).OrderBy(point => (point - sight).LengthSquared()).Take(own)];
            int before = met;
            foreach (Double3 point in points)
            {
                drawn++;
                Double3 end = point + (ArcHoverMath.SafeNormal(point - sight) * PastPoint);
                if (hull.Meet(sight.ToVector3D(), end.ToVector3D(), 0) is not { } entry
                    || (collision is not null && !Clear(sight, entry.Point, ArcExplosionDefaults.PartOcclusionTraceChannel, CollisionComplexity.Simple)))
                {
                    continue;
                }

                met++;
                ArcBlastedPart known = reached.GetValueOrDefault(entry.PartId) is { Lines: > 0 } hit ? hit : new ArcBlastedPart(entry.PartId, 0, double.MaxValue);
                reached[entry.PartId] = known with { Lines = known.Lines + ((double)own / points.Length), Distance = Math.Min(known.Distance, (entry.Point - sight).Length()) };
            }

            // Only other parts stand in front of it.
            if (met > before)
            {
                _ = reached.TryAdd(near[place].PartId, new ArcBlastedPart(near[place].PartId, 0, near[place].Distance));
            }
        }

        return ArcExplosionRules.PartShares(explosion.Area, reached.Values, lines, drawn > 0 ? (double)met / drawn : 0, parts);
    }

    /// <summary>The players a shock reaches: those whose body its sphere touches, unless the world stands between.</summary>
    /// <param name="origin">The sphere's middle, in world centimetres.</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <param name="players">The players in the raid; it spares the dead.</param>
    /// <returns>Their target components (see <see cref="ArcSensedPlayer"/>).</returns>
    public IEnumerable<ulong> Shocked(Vector3D origin, double radius, IEnumerable<ArcSensedPlayer> players)
    {
        return Around(origin, radius, false, players, []).Players.Select(player => player.Target);
    }

    /// <summary>Whom a wave without damage of its own reaches: the players and ARCs whose body its sphere touches.</summary>
    /// <param name="origin">The sphere's middle, in world centimetres.</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <param name="throughWalls">Whether it also reaches those the world stands in front of.</param>
    /// <param name="players">The players in the raid; it spares the dead.</param>
    /// <param name="arcs">The ARCs in the raid that are no wrecks.</param>
    /// <returns>Whom it reaches.</returns>
    public BlastReach Around(Vector3D origin, double radius, bool throughWalls, IEnumerable<ArcSensedPlayer> players, IEnumerable<ArcBlastBody> arcs)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(arcs);
        Double3 from = Double3.From(origin);
        return new BlastReach(
        [
            .. players.Where(player => player.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno)
                .Select(player => (player.Target, player.Location, Half: HalfHeight(player)))
                .Select(player => (player.Target, player.Half, Centre: Double3.From(player.Location) + new Double3(0, 0, player.Half)))
                .Where(player => Nearest(from, player.Centre, standing.Radius, player.Half) <= radius
                    && (throughWalls || Reaches(from, player.Centre, standing.Radius, player.Half, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex)))
                .Select(player => new ReachedPlayer(player.Target, (player.Centre - from).ToVector3D())),
        ],
        [
            .. arcs.Where(arc => Near(from, from, arc, radius, throughWalls) is not null)
                .Select(arc => new ReachedArc(arc.Index, (Double3.From(arc.Centre) - from).ToVector3D())),
        ]);
    }

    /// <summary>Whether the world leaves a line open from a point to a player's body, as for a blast.</summary>
    /// <param name="from">The point, in world centimetres.</param>
    /// <param name="player">The player.</param>
    /// <returns>Whether it does; true without collision.</returns>
    internal bool Sees(Double3 from, ArcSensedPlayer player)
    {
        double half = HalfHeight(player);
        return Reaches(from, Double3.From(player.Location) + new Double3(0, 0, half), standing.Radius, half, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex);
    }

    /// <summary>Whether the world leaves a line open from a point to an ARC, taken as the ball around it.</summary>
    /// <param name="from">The point, in world centimetres.</param>
    /// <param name="arc">The ARC.</param>
    /// <returns>Whether it does; true without collision.</returns>
    internal bool Sees(Double3 from, ArcBlastBody arc) =>
        Reaches(from, Double3.From(arc.Centre), arc.Radius, arc.Radius, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex);

    /// <summary>Whether the world leaves the line between two points open.</summary>
    /// <param name="from">The one, in world centimetres.</param>
    /// <param name="to">The other.</param>
    /// <returns>Whether it does; true without collision.</returns>
    internal bool Sees(Double3 from, Double3 to) => collision is null || Clear(from, to, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex);

    /// <summary>The player a ball is inside of, if any; it passes through the dead.</summary>
    /// <param name="centre">The ball's middle, in world centimetres.</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <param name="players">The players in the raid.</param>
    /// <returns>The shortest way out of the first such player (unit) and how far that is, in centimetres; null for none.</returns>
    public (Vector3D Way, double Depth)? Touched(Vector3D centre, double radius, IEnumerable<ArcSensedPlayer> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        Double3 ball = Double3.From(centre);
        foreach (ArcSensedPlayer player in players.Where(player => player.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno))
        {
            double halfHeight = HalfHeight(player);
            double half = Math.Max(halfHeight - standing.Radius, 0);
            Double3 middle = Double3.From(player.Location) + new Double3(0, 0, halfHeight);
            Double3 off = ball - (middle with { Z = Math.Clamp(ball.Z, middle.Z - half, middle.Z + half) });
            double depth = radius + standing.Radius - off.Length();
            if (depth > 0 && off != default)
            {
                return (off.Normalized().ToVector3D(), depth);
            }
        }

        return null;
    }

    /// <summary>The players a ball that charges runs into: those it touches where it is or where it gets to, with nothing between them.</summary>
    /// <param name="from">The ball's middle, in world centimetres.</param>
    /// <param name="to">Where its middle gets to.</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <param name="players">The players in the raid.</param>
    /// <param name="hits">Takes each player's target component and the middle of their body.</param>
    public void Ram(Vector3D from, Vector3D to, double radius, IReadOnlyList<ArcSensedPlayer> players, ICollection<(ulong Target, Vector3D Middle)> hits)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(hits);
        Double3 start = Double3.From(from);
        Double3 way = Double3.From(to) - start;
        double squared = way.LengthSquared();
        foreach (ArcSensedPlayer player in players)
        {
            if (player.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno))
            {
                continue;
            }

            double halfHeight = HalfHeight(player);
            Double3 middle = Double3.From(player.Location) + new Double3(0, 0, halfHeight);
            double along = squared > 0 ? Math.Clamp(Double3.Dot(middle - start, way) / squared, 0, 1) : 0;
            Double3 ball = start + (way * along);
            if (Nearest(ball, middle, standing.Radius, halfHeight) <= radius
                && (collision is null || Reaches(ball, middle, standing.Radius, halfHeight, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Simple)))
            {
                hits.Add((player.Target, middle.ToVector3D()));
            }
        }
    }

    private double HalfHeight(ArcSensedPlayer player) => HalfHeight(standing, player);

    /// <summary>Half the height of a player's capsule in their stance.</summary>
    /// <param name="standing">The capsule of a standing character.</param>
    /// <param name="player">The player.</param>
    /// <returns>Half its height, in centimetres.</returns>
    public static double HalfHeight(PlayerStartCapsule standing, ArcSensedPlayer player)
    {
        bool low = player.Crouched || player.Status == PlayerStateStatus.Dbno || player.Stance is CharacterStance.Crouch or CharacterStance.Slide or CharacterStance.Dbno;
        return low ? Math.Min(GroundContactParameters.CrouchedHalfHeight, standing.HalfHeight) : standing.HalfHeight;
    }

    // Distance from a point to an upright capsule, 0 inside it.
    private static double Nearest(Double3 from, Double3 centre, double radius, double halfHeight)
    {
        double half = Math.Max(halfHeight - radius, 0);
        Double3 axis = centre with { Z = Math.Clamp(from.Z, centre.Z - half, centre.Z + half) };
        return Math.Max((axis - from).Length() - radius, 0);
    }

    // The share of a blast from a ball that reaches a character: what each clear line from the ball to the body adds, whose
    // middle counts most and whose head more than the rest. One that touches the ball is not covered at all.
    private double Uncovered(Double3 from, BlastSource source, Double3 centre, double radius, double halfHeight)
    {
        Double3 toward = centre - from;
        if (collision is null || toward.Length() <= source.Radius + radius)
        {
            return 1;
        }

        double flat = Math.Sqrt((toward.X * toward.X) + (toward.Y * toward.Y));
        Double3 side = flat > 0 ? new Double3(toward.Y / flat, -toward.X / flat, 0) : new Double3(0, 1, 0);
        double wide = radius * LooksWithin;
        Double3 high = new(0, 0, halfHeight - radius + wide);
        BlastLines lines = source.Lines ?? ArcExplosionDefaults.SourceLines;
        double clear = (Open(from, centre) ? lines.Middle : 0)
            + (Open(from + new Double3(0, 0, source.Radius * source.Top), centre + high) ? lines.Head : 0)
            + (Open(from - new Double3(0, 0, source.Radius * source.Bottom), centre - high) ? lines.Other : 0)
            + (Open(from + (side * (source.Radius * source.Side)), centre + (side * wide)) ? lines.Other : 0)
            + (Open(from - (side * (source.Radius * source.Side)), centre - (side * wide)) ? lines.Other : 0);
        return Math.Min(clear, 1);

        bool Open(Double3 at, Double3 to) => Clear(at, to, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex);
    }

    // Whether a line from the blast to any of the body's points is clear.
    private bool Reaches(Double3 from, Double3 centre, double radius, double halfHeight, CollisionChannel channel, CollisionComplexity complexity)
    {
        return collision is null || Clear(from, centre, channel, complexity)
            || Looks(from, centre, radius, halfHeight).Any(point => Clear(from, point, channel, complexity));
    }

    // The share of the lines from the blast to a character, to the middle and to each other point, that are clear.
    private double Exposed(Double3 from, Double3 centre, double radius, double halfHeight)
    {
        if (collision is null)
        {
            return 1;
        }

        Double3[] points = [centre, .. Looks(from, centre, radius, halfHeight)];
        return (double)points.Count(point => Clear(from, point, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex)) / points.Length;
    }

    // The points of a body a blast looks at besides its middle.
    private static IEnumerable<Double3> Looks(Double3 from, Double3 centre, double radius, double halfHeight)
    {
        Double3 toward = centre - from;
        double flat = Math.Sqrt((toward.X * toward.X) + (toward.Y * toward.Y));
        bool steep = Math.Abs(toward.Z) > halfHeight && Math.Atan2(Math.Abs(toward.Z), flat) * 180 / Math.PI > SteepDegrees;
        Double3 away = flat > 0 ? new Double3(toward.X / flat, toward.Y / flat, 0) : new Double3(1, 0, 0);
        Double3 side = new(-away.Y, away.X, 0);
        return (steep ? s_steepPoints : s_points).Select(point =>
            centre + (side * (point.X * radius)) + (away * (point.Y * radius)) + new Double3(0, 0, point.Z * halfHeight));
    }

    private bool Clear(Double3 from, Double3 to, CollisionChannel channel, CollisionComplexity complexity)
    {
        Double3 line = to - from;
        double length = line.Length();
        return !(length > 0) || collision!.Raycast(from.ToVector3D(), line.Normalized().ToVector3(), length, channel, complexity) is null;
    }

    private static Vector3D Direction(Double3 from, Double3 to)
    {
        Double3 line = to - from;
        return line.LengthSquared() > 0 ? line.Normalized().ToVector3D() : default;
    }
}
