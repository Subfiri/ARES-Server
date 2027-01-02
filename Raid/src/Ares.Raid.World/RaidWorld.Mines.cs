using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The mines raiders put down.</content>
public sealed partial class RaidWorld
{
    /// <summary>The mines raiders put down. Used on the game loop only.</summary>
    public WorldMines Mines { get; }

    /// <summary>What clients are sent about the mines.</summary>
    public MineBunches MineBunches { get; }

    // Where a raider who looks somewhere can put a mine, a barricade, a zipline, a Door Blocker or a beacon; null while the client says no view, or in
    // a raid without collision. A beacon goes nowhere in a raid that opens none of its panels, or that has as many as clients can be shown,
    // a zipline nowhere while the client does not say where the raider stands. No anchor of one stands on the Frigate.
    internal MinePlacing? PlacingFor(CameraView? view, double now, Vector3D? feet = null) => view is { } looks && Collision is not null
        ? new MinePlacing(Collision, looks, StandingRaiders, WorldSeconds(now),
            BeaconPanels is { Opens: true } && Beacons.All.Count < Channels.BeaconDrops.Count ? Beacons.Standing(WorldSeconds(now)) : null)
        {
            Barricades = [.. Barricades.Live],
            Arcs = ArcIn,
            Feet = feet,
            Doors = BlockerPlacesOn,
            ArcBetween = ArcBetween,
            NoAnchorOn = Frigate?.Arrival.Package,
        }
        : null;

    // Sets up a mine a raider put down.
    internal void PutDown(RaidPlayer player, PlacedMine placed, double now)
    {
        Mines.Place(PlacedBy(player.Id, placed.Place.Location), placed, WorldSeconds(now));
    }

    // A raider disarms a mine: it is gone, and its item lies there for anybody to take. False for one that is not standing any more.
    internal bool Disarm(int index, long by, double world)
    {
        if (!Mines.Disarm(index, world))
        {
            return false;
        }

        RaidMine mine = Mines.All[index];
        LeaveItem(by, mine.Mine.TechnicalName, mine.Location, mine.Rotation, world);
        return true;
    }

    // The raider who put something down at a place, as they are now.
    private RoundShooter PlacedBy(long id, Vector3D place)
    {
        WorldPlayer? world = State.FindPlayer(id);
        RaidPlayer? player = Player(id);
        return new RoundShooter(id, checked((uint)(world?.Pawn ?? 0)), world?.AiTarget ?? 0, player?.Motion?.Motion.Position ?? place, player?.Vanished ?? false);
    }

    // The mine a client names by its actor or by the interaction that disarms it.
    internal RaidMine? MineOf(ulong guid, bool interaction) =>
        MineBunches.IndexOf(guid, interaction) is { } index && index < Mines.All.Count ? Mines.All[index] : null;

    // Whether two raiders are the same or in one squad.
    internal bool AreFriends(long owner, long other) => owner == other
        || (State.FindPlayer(owner) is { } first && State.FindPlayer(other) is { } second && first.Squad == second.Squad);

    // The middles of the characters that are not down.
    private IEnumerable<Vector3D> StandingRaiders() => SensedPlayers().Where(player => player.Status == PlayerStateStatus.Alive).Select(Middle);

    private static Vector3D Middle(ArcSensedPlayer player) =>
        player.Location with { Z = player.Location.Z + ArcBlast.HalfHeight(PlayerStartCapsule.Group, player) };

    private List<MineVisitor> MineVisitors() =>
    [
        .. SensedPlayers().Where(player => player.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno).Select(player => new MineVisitor(PlayerOf(player.Target)?.Id ?? 0,
            Middle(player), PlayerStartCapsule.Group.Radius, ArcBlast.HalfHeight(PlayerStartCapsule.Group, player), ArcRoutes.Distance(default, player.Velocity))),
        .. Arcs.Bodies.SelectMany(MineVisitors),
    ];

    // An ARC as mines notice it: the ball around it, or, where the shapes of its parts are known, what of them is near a mine.
    private IEnumerable<MineVisitor> MineVisitors(ArcBlastBody arc)
    {
        double speed = ArcRoutes.Distance(default, arc.Velocity);
        return arc.Hull is not { } hull
            ? [new MineVisitor(null, arc.Centre, arc.Radius, arc.Radius, speed)]
            : Mines.All.Where(mine => !mine.Gone).SelectMany(mine => hull.Within(Double3.From(mine.Location), mine.Mine.Trigger.Radius))
                .Select(part => new MineVisitor(null, part.Point.ToVector3D(), 0, 0, speed));
    }

    // Lands a bullet that hit neither an ARC nor a player on the mine it hit, if it did.
    private void HitMine(BulletHit hit)
    {
        if (MineOf(hit.Actor, interaction: false) is not { } mine || hit.Shot is not { Damage: { Damage.Physical: > 0 } damage })
        {
            return;
        }

        Mines.Hit(mine.Index, damage.Damage.Physical * Falloff(hit, damage), hit.Shooter, WorldSeconds(hit.At));
    }

    // Lands a raider's bullet on the mine an ARC laid.
    private void HitArcMine(BulletHit hit)
    {
        if (hit.Shot is { Damage: { Damage.Physical: > 0 } damage })
        {
            Arcs.MineOf(hit.Actor)?.Hit(damage.Damage.Physical * Falloff(hit, damage));
        }
    }

    // The share of a bullet's damage left at the distance it flew.
    private double Falloff(BulletHit hit, ShotDamage damage) =>
        ArcDamageCalculator.Falloff(GameData.ArcDamage, damage, ArcRoutes.Distance(Shooter(hit)?.Location ?? hit.TraceStart, hit.ImpactPoint));

    // What a mine does to those around it as it bursts.
    private void Burst(RaidMine mine)
    {
        if (mine.Mine.Burst.Blast is { Damage: { } damage } blast)
        {
            Hurt(mine.Owner, mine.Mine.TechnicalName, mine.Location, blast.Area, damage, blast.HurtsOwner);
        }

        if (mine.Mine.Burst.Blast is { Effects.Count: > 0 } shock)
        {
            Stun(mine.Owner.Id, mine.Location, shock);
        }

        if (mine.Mine.Burst.Push is { } push)
        {
            Shove(mine.Owner.Id, mine.Location, push, GameData.Mines.PushesThroughWalls);
        }

        Leave(mine.Mine.Burst.Leaves, mine.Location, mine.Owner, mine.Mine.TechnicalName, mine.Since);
    }

    // Stuns the raiders and ARCs around a mine, a trap or a grenade that applies such effects. An ARC does not learn from it whose it was.
    private void Stun(long owner, Vector3D place, JumpMineBlast blast)
    {
        GameplayEffectDefinition? stun = ElectrifiedEffects.BlastStuns.FirstOrDefault(stun => blast.Effects.Contains(stun.EffectClass, StringComparer.Ordinal));
        ArcStunRules rules = GameData.Mines.ArcStun;
        double arcSeconds = blast.Effects.Contains(GameNames.ElectrifiedEffects.StrongArcStun, StringComparer.Ordinal) ? rules.Seconds
            : blast.Effects.Contains(GameNames.ElectrifiedEffects.WeakArcStun, StringComparer.Ordinal) ? rules.CoilSeconds
            : 0;
        BlastReach? reach = stun is not null || arcSeconds > 0 ? Arcs.Around(place, blast.Area.Radius, !blast.Area.Occluded) : null;
        double now = Clock();
        foreach (ReachedPlayer reached in reach?.Players ?? [])
        {
            if (stun is not null && Unsheltered(reached.Target) is { } player && (blast.HurtsOwner || player.Id != owner) && CanHinder(owner, player))
            {
                player.Electrification.Electrify(WorldSeconds(now), stun);
            }
        }

        foreach (ReachedArc reached in arcSeconds > 0 ? reach?.Arcs ?? [] : [])
        {
            Arcs.Stun(Arcs.All[reached.Index], now + arcSeconds, rules.Thrust);
        }
    }

    // Pushes everyone around a mine or a drop away from it, its owner and their squad too. An ARC does not learn from it whose it was.
    private void Shove(long owner, Vector3D place, JumpMinePush push, bool throughWalls)
    {
        double radius = ForceMagnitudes.Radius(push.Reach);
        Shove(owner, place, push.Weakens ? BlastPush.Even(radius, push.Force, ForceMagnitude.VerySmall) : Even(radius, push.Force), throughWalls);
    }

    // A push that is as strong everywhere within its reach.
    private static BlastPush Even(double radius, ForceMagnitude force) => new(radius, [new BlastPushStep(double.PositiveInfinity, force)]);

    private void Shove(long owner, Vector3D place, BlastPush strength, bool throughWalls, bool arcs = true)
    {
        if (Arcs.Around(place, strength.Radius, throughWalls) is not { } reach)
        {
            return;
        }

        foreach (ReachedPlayer reached in reach.Players)
        {
            if (Unsheltered(reached.Target) is { } player && CanHinder(owner, player))
            {
                player.Shove(new Push(strength.At(Double3.From(reached.Way).Length()), reached.Way));
            }
        }

        foreach (ReachedArc reached in arcs ? reach.Arcs : [])
        {
            Double3 way = Double3.From(reached.Way);
            Arcs.ApplyBulletHit(Arcs.All[reached.Index], (Double3.From(place) + way).ToVector3D(), reached.Way, strength.At(way.Length()));
        }
    }

    // The player behind a target, for what a mine or a drop does besides damage; null for one the pod of an extraction capsule shelters.
    private RaidPlayer? Unsheltered(ulong target) => PlayerOf(target) is { Sheltered: false } player ? player : null;

    // The damage of something a raider put down, threw or called, such as a mine that bursts or a drop that lands. Raiders take more or
    // less of it than ARCs by a factor. A throwable has a number, by which what a single one does is added up.
    private void Hurt(RoundShooter owner, string name, Vector3D place, BlastArea area, ArcAttackDamage damage, bool hurtsOwner, double raiderFactor = 1,
        int? thrown = null)
    {
        ArcExplosion explosion = new(0, name, [], 0, false, "", 0, 0, "", 0, "", [damage], area, []);
        foreach ((ulong target, _, PlayerHit hit, Vector3D toward) in Arcs.Explode(explosion, place, owner, Clock(), thrown)?.Players ?? [])
        {
            if (PlayerOf(target) is not { } player || (player.Id == owner.Id && !hurtsOwner))
            {
                continue;
            }

            PlayerHitSource shown = new(owner.Pawn, null, null, place, place, new Vector3D(-toward.X, -toward.Y, -toward.Z), GameData.Data.Names.ExplosiveDamageTag) { Item = name };

            // What nobody placed has no attacker.
            PlayerHit taken = hit with { Damage = [.. hit.Damage.Select(part => part with { Amount = part.Amount * raiderFactor })] };
            PlayerDamage.Apply(player, taken, owner.Id == 0 ? name : string.Create(CultureInfo.InvariantCulture, $"player {owner.Id} ({name})"), shown,
                attacker: owner.Id == 0 || owner.Id == player.Id ? null : owner.Id);
        }
    }
}
