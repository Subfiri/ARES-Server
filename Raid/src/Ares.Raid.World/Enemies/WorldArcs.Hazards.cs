using System.Globalization;
using System.Numerics;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Abilities.Hazards;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// What ARCs throw that does harm later (<see cref="WorldArcHazard"/>): mines on the ground, and pods that burst into
/// seekers whose trails turn to lightning.
/// </summary>
public sealed partial class WorldArcs
{
    // Name of the log line of each mine that blows up and each trail that ignites.
    private const string HazardEventName = "raid_arc_hazard";

    // How long clients can still be told of something that is over, in seconds.
    private const double EndedHazardSeconds = 5;

    // Seconds between two looks for ARCs that walk into a mine.
    private const double MineTouchSeconds = 0.25;

    private readonly List<WorldArcHazard> _hazards = [];

    // The mines still in the air: when each lands, and where.
    private readonly List<(WorldArc Arc, ArcMineLayer Layer, ArcBulletImpact Impact, double At)> _minesInAir = [];

    // The kinds of ARC with hazards that were in the raid, and the class paths of what they throw.
    private readonly HashSet<ArcClass> _throwers = [];
    private readonly List<string> _hazardPaths = [];
    private int _throwersLookedAt;
    private int _hazardsThrown;
    private double _minesTouchedAt;

    /// <summary>How long the lightning of a trail stuns an ARC, and its push on its thrusters; without, it does not.</summary>
    public ArcStunRules? TrailStun { get; init; }

    /// <summary>What ARCs threw that is there now or was a moment ago, in the order it came to be.</summary>
    public IReadOnlyList<WorldArcHazard> Hazards => _hazards;

    /// <summary>
    /// The class paths of the actors that ARCs in the raid so far can throw, in the order they first came. Each ARC is looked
    /// at once, however often this is asked.
    /// </summary>
    public IReadOnlyList<string> HazardPaths
    {
        get
        {
            for (; _throwersLookedAt < _arcs.Count; _throwersLookedAt++)
            {
                ArcClass arc = _arcs[_throwersLookedAt].Class;
                if (_builds[arc].Hazards is { } hazards && _throwers.Add(arc))
                {
                    _hazardPaths.AddRange(hazards.ActorClasses());
                }
            }

            return _hazardPaths;
        }
    }

    /// <summary>What an ARC threw, by its number in the raid, or null once it is gone. Every player asks for each of them on every tick.</summary>
    /// <param name="number">The number.</param>
    /// <returns>It.</returns>
    internal WorldArcHazard? HazardOf(int number)
    {
        // They are in the order of their numbers, so half of what is left is ruled out each time.
        (int from, int to) = (0, _hazards.Count - 1);
        while (from <= to)
        {
            int middle = (from + to) / 2;
            WorldArcHazard hazard = _hazards[middle];
            if (hazard.Number == number)
            {
                return hazard;
            }

            (from, to) = hazard.Number < number ? (middle + 1, to) : (from, middle - 1);
        }

        return null;
    }

    /// <summary>The mine on the ground a client names by its actor, or null.</summary>
    /// <param name="guid">The actor's network id.</param>
    /// <returns>The mine.</returns>
    internal ArcMineItem? MineOf(ulong guid) => _hazards.Find(hazard => hazard.Guid == guid && hazard.EndedAt is null) as ArcMineItem;

    double? IArcSurroundings.LayMine(WorldArc arc, ArcMineLayer layer, Vector3D from, Vector3 velocity, double now)
    {
        if (Collision is null || ArcBulletTrace.Trace(Collision, from, velocity, ArcMineFlight.Range, ArcMineFlight.GravityScale) is not { } impact)
        {
            return null;
        }

        _minesInAir.Add((arc, layer, impact, now + impact.Seconds));
        return now + impact.Seconds;
    }

    void IArcSurroundings.TimeOutMines(WorldArc arc, double now) => TimeOutMines(arc, now);

    void IArcSurroundings.ThrowPod(WorldArc arc, ArcTrailStrike strike, Vector3D from, Vector3D velocity, ulong target, Vector3D targetAt, double now) =>
        _hazards.Add(new ArcPodItem(_hazardsThrown++, arc, strike, _builds[arc.Class].Profile.Hazards!.Strike!, from, velocity, target, targetAt, Collision, now));

    IReadOnlyList<ReachedPlayer> IArcSurroundings.Near(Vector3D origin, double radius) => Around(origin, radius, throughWalls: false)?.Players ?? [];

    int IArcSurroundings.Tell(WorldArc sender, ulong target, Vector3D place, double range, double awareness, double now) =>
        Alert(sender, Pose(sender).Location, range, new ArcGroupAlert(target, place, awareness, now));

    // What the abilities of a new ARC that lands are; none for one that does not, or without their game data.
    private IArcAbility[] HazardsOf(ArcClass arc, ArcGround? ground, ArcCapabilitySequence sequence, ArcFireLog log, int seed)
    {
        if (ground is ArcFerrying ferry)
        {
            return FerryAbilitiesOf(arc, ferry, sequence, log);
        }

        if (ground is not ArcFloating floating || arc.Landing is not { } landing || _builds[arc] is not { Hazards: { } hazards, Profile.Hazards: { } profile })
        {
            return [];
        }

        ArcThumping? thumping = hazards.Thump is { } thump ? new ArcThumping(thump, landing.Thump, floating, sequence, log) : null;
        IArcAbility?[] abilities =
        [
            hazards.Hull is { } hull ? new ArcHullHeating(hull, floating) : null,
            hazards.Mines is { } mines ? new ArcMineLaying(mines, landing.Mines, floating, sequence, log, seed) : null,
            thumping,
            .. hazards.Takeoffs.Select(takeoff => new ArcTakingOff(takeoff, takeoff.Emergency ? landing.EmergencyTakeoff : landing.Takeoff, floating, thumping, sequence, log)),
            hazards.Strike is { } strike && profile.Strike is { } tuned ? new ArcTrailStriking(strike, landing.Strike, tuned, sequence, log, unchecked(seed * 31)) : null,
            hazards.Alert is { } alert ? new ArcAlertCalling(alert, landing.Alert, profile.Alert, sequence, log) : null,
        ];
        return [.. abilities.OfType<IArcAbility>()];
    }

    // The mines of an ARC that left or died blow up by themselves some time later.
    private void TimeOutMines(WorldArc arc, double now)
    {
        foreach (ArcMineItem mine in _hazards.OfType<ArcMineItem>().Where(mine => mine.Arc == arc && mine.EndedAt is null && double.IsPositiveInfinity(mine.TimesOutAt)))
        {
            Random random = new(unchecked((_motions[arc.Index].Seed * 397) ^ mine.Number));
            mine.TimesOutAt = now + ArcHoverMath.Lerp(mine.Layer.Mine.MinTimeoutSeconds, mine.Layer.Mine.MaxTimeoutSeconds, random.NextDouble());
        }
    }

    // Everything ARCs threw goes on: mines land, feel and blow up, pods fly and burst, seekers fly and their trails ignite.
    private void AdvanceHazards(double now)
    {
        if (_hazards.Count == 0 && _minesInAir.Count == 0)
        {
            return;
        }

        LandMines(now);
        _hazards.RemoveAll(hazard => hazard.EndedAt is { } ended && now - ended > EndedHazardSeconds);
        IReadOnlyList<ArcSensedPlayer> players = Players?.Invoke() ?? [];
        bool touches = now - _minesTouchedAt >= MineTouchSeconds;
        ArcBlastBody[] bodies = touches ? [.. Bodies] : [];
        _minesTouchedAt = touches ? now : _minesTouchedAt;

        // What a pod bursts into joins at the end and flies from the next time on.
        int count = _hazards.Count;
        for (int index = 0; index < count; index++)
        {
            switch (_hazards[index])
            {
                case { EndedAt: not null }:
                    break;
                case ArcMineItem mine:
                    AdvanceMine(mine, players, bodies, now);
                    break;
                case ArcPodItem pod when pod.Fly(now):
                    Burst(pod, players, now);
                    break;
                case ArcSeekerItem seeker:
                    AdvanceSeeker(seeker, players, now);
                    break;
            }
        }
    }

    private void LandMines(double now)
    {
        for (int index = 0; index < _minesInAir.Count; index++)
        {
            (WorldArc arc, ArcMineLayer layer, ArcBulletImpact impact, double at) = _minesInAir[index];
            if (at > now)
            {
                continue;
            }

            _motions[arc.Index].FireLog.Add(new ArcImpactMessage(at, impact, layer.ProjectileClass));
            _hazards.Add(new ArcMineItem(_hazardsThrown++, arc, layer, impact.Point, impact.Normal, at));
            _minesInAir.RemoveAt(index--);
        }
    }

    private void AdvanceMine(ArcMineItem mine, IReadOnlyList<ArcSensedPlayer> players, ArcBlastBody[] bodies, double now)
    {
        if (double.IsPositiveInfinity(mine.TimesOutAt) && (mine.Arc.Destroyed || IsWreck(mine.Arc)))
        {
            TimeOutMines(mine.Arc, now);
        }

        bool touched = Array.Exists(bodies, body => body.Index != mine.Arc.Index && ArcRoutes.Distance(body.Centre, mine.Location) <= body.Radius);
        if (!mine.Feel(now, players) && !touched)
        {
            return;
        }

        mine.End(now, ArcGrenades.Exploded);
        ArcMineLayer layer = mine.Layer;
        ArcExplosion explosion = Explosion(layer.Capability, layer.AbilityClass, layer.Mine.DamageEffect, layer.Mine.Damage, layer.Mine.Area) with { Push = PushOf(layer.Mine) };
        ArcBlastHits? hits = Reach(mine.Arc, explosion, mine.Origin);
        DamageEvents.Add(new ArcDamageLogEntry(HazardEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(mine.Arc)} mine {mine.Number} blew up after {now - mine.Since:0.0} s, reaching {hits?.Players.Count ?? 0} players and {hits?.Arcs.Count ?? 0} ARCs")));
        Hurt(mine.Arc, explosion, mine.Origin, hits, now);
    }

    private static BlastPush PushOf(ArcMine mine)
    {
        double radius = ForceMagnitudes.Radius(mine.Push.Reach);
        return mine.Push.Weakens ? BlastPush.Even(radius, mine.Push.Force, ForceMagnitude.VerySmall) : new BlastPush(radius, [new BlastPushStep(1, mine.Push.Force)]);
    }

    private void Burst(ArcPodItem pod, IReadOnlyList<ArcSensedPlayer> players, double now)
    {
        pod.End(now, ArcGrenades.Burst);
        ArcSensedPlayer target = players.FirstOrDefault(player => player.Target == pod.Target);
        Vector3D at = target.Perceivable && target.Target != 0 ? target.Location : pod.TargetAt;
        Random random = new(unchecked((_motions[pod.Arc.Index].Seed * 397) ^ pod.Number));
        foreach ((Vector3D velocity, Double3 aside) in pod.Burst(random, at))
        {
            _hazards.Add(new ArcSeekerItem(_hazardsThrown++, pod, _builds[pod.Arc.Class].Profile.Hazards!.Strike!, velocity, aside, at, Collision, now));
        }
    }

    private void AdvanceSeeker(ArcSeekerItem seeker, IReadOnlyList<ArcSensedPlayer> players, double now)
    {
        seeker.Fly(now, players);
        if (seeker.IgnitedAt is null)
        {
            return;
        }

        ArcTrailSeeker trail = seeker.Strike.Seeker;
        (IReadOnlyList<Vector3D> points, bool atEnd) = seeker.Burn(now);
        BlastArea along = new(seeker.ActorPath, trail.Radius, [new FloatCurveKey(0, 1, CurveInterpolation.Constant, 0, 0)], true);
        for (int index = 0; index < points.Count; index++)
        {
            bool last = atEnd && index == points.Count - 1;
            seeker.Touched.Clear();
            Touch(seeker, points[index], along, 1, players);
            if (last && trail.EndArea is { } end)
            {
                Touch(seeker, points[index], end, trail.EndFactor, players);
            }

            Strike(seeker, last, now);
        }

        if (!atEnd)
        {
            return;
        }

        DamageEvents.Add(new ArcDamageLogEntry(HazardEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(seeker.Arc)} trail {seeker.Number} of {seeker.Trail.Count} points burnt through, having struck {seeker.Struck.Count}")));
        seeker.End(now, null);
    }

    // Whom the lightning reaches at a place of its trail: each keeps the worst it did to them so far.
    private void Touch(ArcSeekerItem seeker, Vector3D place, BlastArea area, double factor, IReadOnlyList<ArcSensedPlayer> players)
    {
        ArcTrailSeeker trail = seeker.Strike.Seeker;
        ArcExplosion onPlayers = Explosion(seeker.Strike, trail.CharacterDamage * factor, area);
        foreach (ArcBlastPlayerHit hit in Blast?.Resolve(onPlayers, place, players, []).Players ?? [])
        {
            seeker.Remember(hit.Target, new ArcTrailHit(place, hit.Share * factor, onPlayers, hit, null));
        }

        ArcExplosion onArcs = Explosion(seeker.Strike, trail.ArcDamage * factor, area);
        foreach (ArcBlastArcHit hit in Blast?.Resolve(onArcs, place, [], Bodies.Where(body => body.Index != seeker.Arc.Index)).Arcs ?? [])
        {
            seeker.Remember(_arcs[hit.Index].Guid, new ArcTrailHit(place, hit.Share * factor, onArcs, null, hit));
        }
    }

    // The lightning strikes those it has passed by, or everybody it touched once it is at its end.
    private void Strike(ArcSeekerItem seeker, bool everybody, double now)
    {
        foreach (ArcTrailHit hit in seeker.Passed(everybody))
        {
            if (hit.Player is { } player)
            {
                BlastLanded?.Invoke(new ArcBlastLanding(seeker.Arc, hit.Place, player) { Effect = hit.Explosion.DamageEffect, Stun = hit.Explosion.DamageEffect });
            }
            else if (hit.Body is { } body)
            {
                Hurt(seeker.Arc, hit.Explosion, hit.Place, new ArcBlastHits([], [body]), now, seeker.Strike.Seeker.DamageType);
                if (TrailStun is not null)
                {
                    Stun(_arcs[body.Index], now + TrailStun.Seconds, TrailStun.Thrust);
                }
            }
        }
    }

    private static ArcExplosion Explosion(ArcTrailStrike strike, double damage, BlastArea area) =>
        Explosion(strike.Capability, strike.AbilityClass, strike.Seeker.Effects.Count > 0 ? strike.Seeker.Effects[0] : "", new ArcAttackDamage(strike.Seeker.DamageType, damage), area);

    private static ArcExplosion Explosion(ArcTimedCapability capability, string ability, string effect, ArcAttackDamage damage, BlastArea area) =>
        new(capability.CapabilityId, capability.Name, capability.PartIds, capability.RequiredIntactness, false, capability.StateMachineClass, 0, 0, ability, 0, effect, [damage], area, []);
}
