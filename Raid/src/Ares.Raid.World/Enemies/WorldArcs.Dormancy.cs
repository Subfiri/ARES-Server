using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The raid's ARCs that sleep because no player is near (<see cref="ArcAiState.Dormant"/>): they neither move nor look, so
/// a full map costs little more than the ARCs around its players. An idle ARC sleeps past its own distance
/// (<see cref="Ares.Common.Game.Enemies.ArcAwarenessProfile.DormantDistance"/>), or where no client has it anymore; one that
/// rolls or crawls stops first, as clients may still have it. A giant never sleeps while it lives. A wreck sleeps where no
/// client has it, once it lies still. What reaches a sleeping ARC, such as a shot or its group's alert, wakes it at once.
/// </summary>
public sealed partial class WorldArcs
{
    // Seconds between two looks at who is near whom.
    private const double DormancyInterval = 0.5;

    // How far past the distance clients have an ARC at a player must be before it sleeps, in centimetres: further than a
    // player gets between two looks, also on a zipline.
    private const double DormancyMargin = 5000;

    private double _dormancyAt = double.NegativeInfinity;

    /// <summary>Whether ARCs that no player is near sleep; without, every ARC of the raid is always awake.</summary>
    public bool Dormancy { get; set; }

    /// <summary>
    /// Where the players in the raid are, vanished ones too: ARCs do not perceive those, but their clients show the ARCs all
    /// the same. Without, where the players are that ARCs perceive (<see cref="Players"/>).
    /// </summary>
    public Func<IReadOnlyList<Vector3D>>? PlayerLocations { get; init; }

    /// <summary>Whether an ARC sleeps because no player is near it.</summary>
    /// <param name="arc">The ARC.</param>
    public bool Sleeps(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Dormant;
    }

    // Puts the ARCs that no player is near to sleep and wakes the others.
    private void Doze(double now)
    {
        if (!Dormancy || now - _dormancyAt < DormancyInterval)
        {
            return;
        }

        _dormancyAt = now;
        IReadOnlyList<Vector3D> players = LocatePlayers();
        for (int index = 0; index < _arcs.Count; index++)
        {
            if (_arcs[index].Destroyed)
            {
                continue;
            }

            // On the ground it first comes to a stop.
            ArcMotion motion = _motions[index];
            bool dozes = motion.Ground is not { NeverSettles: true } && AtEase(_arcs[index], motion) && !Near(_arcs[index], motion, players);
            motion.Dormant = dozes && motion.Ground is not { Settled: false };
            motion.Ground?.Settles = dozes;
        }
    }

    // Whether an ARC has nothing to do but its idle movement: a wreck once it lies still, with its pieces.
    private bool AtEase(WorldArc arc, ArcMotion motion) => IsWreck(arc)
        ? WreckAndPartsAtRest(arc)
        : motion is { Forced: null, Lift: null, Helpless: false, Engaged: null, Hit: null, SelfDestruct: null or { CurrentLeap: null }, Left: null, Pieces: not { Moving: true } } && !Stirred(motion) && !Acts(motion);

    // Whether an ARC noticed something; one without senses never does.
    private static bool Stirred(ArcMotion motion) =>
        motion.Senses?.Perception is { } perception && (perception.Alertness != ArcAiState.Idle || perception.Stimulus is not null);

    // Where the players are, whether ARCs perceive them or not.
    private IReadOnlyList<Vector3D> LocatePlayers() => PlayerLocations?.Invoke() ?? [.. (Players?.Invoke() ?? []).Select(static player => player.Location)];

    private bool Near(WorldArc arc, ArcMotion motion, IReadOnlyList<Vector3D> players)
    {
        Vector3D at = Pose(arc).Location;
        double reach = !IsWreck(arc) && motion.Awareness?.DormantDistance is { } own ? own : arc.Class.NetCullDistance + DormancyMargin;
        return players.Any(player => ArcRoutes.Distance(at, player) <= reach);
    }

    // Wakes an ARC that sleeps once it noticed something or something pushed it. Whether it sleeps on.
    private bool UpdateSleep(WorldArc arc, ArcMotion motion, double now)
    {
        motion.Dormant = motion.Dormant && Dormancy && AtEase(arc, motion) && motion.Ground is not { Settled: false };
        if (motion is { Slept: true, Dormant: false })
        {
            motion.Ground?.Wake(now);
        }

        motion.Slept = motion.Dormant;
        return motion.Dormant;
    }
}
