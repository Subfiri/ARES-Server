using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The missiles that throwables of raiders send.</content>
public sealed partial class RaidWorld
{
    // An explosion goes off this far off what the missile hit, so that the surface does not shield from it, in centimetres.
    private const double MissileClearance = 5;

    private const int ScatterSeedSalt = 0x3C4A;

    /// <summary>The missiles that throwables of raiders send. Used on the game loop only.</summary>
    public ThrownMissiles ThrownMissiles => field ??= new ThrownMissiles(Arcs, Collision, PlayerStartCapsule.Group, SensedPlayers, GameData.ThrownMissiles.Lifetime, Explode);

    /// <summary>What clients are sent about the missiles.</summary>
    public ThrownMissileBunches ThrownMissileBunches => field ??= new ThrownMissileBunches(State.Replication, State, GameData.Data.Items.Throwables);

    // Moves on what raiders threw, and the missiles that came out of it.
    private void AdvanceThrown(double now)
    {
        Grenades.Tick(WorldSeconds(now));
        ThrownMissiles.Advance(now);
    }

    // The ARCs that reach within a distance of a place, by index.
    private IEnumerable<int> ArcsNear(Vector3D place, double distance) =>
        Arcs.Bodies.Where(body => ArcRoutes.Distance(body.Centre, place) <= distance + body.Radius).Select(body => body.Index);

    // Has a throwable send its missiles.
    private void Launch(RaidGrenade grenade)
    {
        switch (grenade.Definition.Missiles)
        {
            case { Flight: { } flight, Seeking: not null }:
                LaunchSeeker(grenade, flight);
                break;
            case { Flight: not null, Sharing: { } sharing } missiles:
                LaunchPack(grenade, missiles, sharing);
                break;
            case { Flight: { } flight }:
                // A Comet Igniter's goes straight down and needs no target.
                _ = ThrownMissiles.Launch(grenade, new ThrownMissileLaunch(new Vector3D(0, 0, -flight.MaxSpeed), flight.MaxSpeed, null, 0, Armed: true), Clock());
                break;
        }
    }

    // A Wolfpack shares its missiles out among the ARCs in reach that nothing of the world hides from it, the nearest first. They scatter,
    // and turn to their targets a moment later. Without an ARC all of them fly off and do no harm.
    private void LaunchPack(RaidGrenade grenade, ThrowableMissiles missiles, MissileSharing sharing)
    {
        Double3 from = Double3.From(grenade.Location);
        MissileScatterTarget[] targets =
        [
            .. Arcs.Bodies.Select(body => (Body: body, Way: Double3.From(body.Centre) - from))
                .Where(arc => arc.Way.Length() <= sharing.Radius + arc.Body.Radius && Open(arc.Way))
                .OrderBy(arc => arc.Way.LengthSquared())
                .Select(arc => new MissileScatterTarget(arc.Body.Index, ArcThreat.Of(Arcs.All[arc.Body.Index].Class) >= sharing.BigThreat, Arcs.Parts(arc.Body.Index))),
        ];
        Random random = new(unchecked((Seed * 397) ^ (ScatterSeedSalt + grenade.Index)));
        IReadOnlyList<ThrownMissileTarget> shared = MissileScatter.Share(missiles.Count, sharing.AtBig, targets, random);
        Double3 flew = Double3.From(grenade.Velocity);
        Double3 ahead = flew.Length() > 1 ? flew.Normalized() : Double3.From(grenade.Rotation.Rotate(new Vector3D(1, 0, 0)));
        for (int missile = 0; missile < missiles.Count; missile++)
        {
            Vector3D leaves = (MissileScatter.Way(ahead, random) * missiles.LaunchSpeed).ToVector3D();
            _ = ThrownMissiles.Launch(grenade, new ThrownMissileLaunch(leaves, GameData.ThrownMissiles.WolfpackSpeed, shared.Count == 0 ? null : shared[missile], missiles.TargetDelay), Clock());
        }

        return;

        bool Open(Double3 way) => way.Length() < 1
            || Collision?.Raycast(grenade.Location, way.ToVector3(), way.Length(), ArcWeaponDefaults.BulletTraceChannel, CollisionComplexity.Complex) is null;
    }

    // A Seeker Grenade's missile goes for the nearest ARC of those that ever came near it. When all of them are destroyed by then it has no target.
    private void LaunchSeeker(RaidGrenade grenade, MissileFlight flight)
    {
        int[] found = [.. grenade.Found.Where(index => Arcs.Body(index) is not null)];
        ThrownMissileTarget? target = found.Length == 0
            ? null
            : new ThrownMissileTarget(found.MinBy(index => ArcRoutes.Distance(Arcs.Body(index)!.Value.Centre, grenade.Location)), null);
        _ = ThrownMissiles.Launch(grenade, new ThrownMissileLaunch(default, flight.MaxSpeed, target, GameData.ThrownMissiles.SeekerAimsAfter), Clock());
    }

    // What a missile does where it hit.
    private void Explode(ThrownMissile missile, ThrownHit? met)
    {
        RaidGrenade grenade = missile.Grenade;
        RoundShooter owner = grenade.Owner;
        Vector3D place = new(missile.Location.X + (missile.HitNormal.X * MissileClearance), missile.Location.Y + (missile.HitNormal.Y * MissileClearance),
            missile.Location.Z + (missile.HitNormal.Z * MissileClearance));

        // Heard first: an ARC that it hits looks for who threw it instead.
        Hear(missile.Missiles.Noise, place);
        CreditHit(owner, grenade.Item, met);
        if (missile.Missiles.Blast is { Damage: { } damage } blast)
        {
            Hurt(owner, grenade.Item, place, blast.Area, damage, blast.HurtsOwner, thrown: grenade.Index);
        }

        if (missile.Missiles.ImpactForce is { } force && met is { Arc: { } hit })
        {
            _ = Arcs.ApplyBulletHit(Arcs.All[hit], missile.Location, missile.Flew, force);
        }

        if (missile.Missiles.Push is { } push)
        {
            Shove(owner.Id, place, push, throughWalls: !missile.Missiles.Blast.Area.Occluded);
        }
    }
}
