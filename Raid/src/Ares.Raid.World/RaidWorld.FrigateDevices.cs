using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World;

/// <content>
/// What damages the shields of the Frigate's power cores, and who hears it. Bullets hurt a shield at its cylinder only, whoever
/// fires them; blows do up to a distance from the cylinder, and explosions wherever they reach the shield, as its shell is no
/// cover from them. Whether fire hurts one is not known: it does not. The shields of the core that raiders raise have no bodies
/// in the way while they go up: only bullets that clients report hurt them then.
/// </content>
public sealed partial class RaidWorld
{
    // No body of a shield is farther (cm) from the middle of its cylinder; with room to spare.
    private const double ShieldExtent = 1000;

    // The bodies of each part of a shield that damage asked for: its cylinder's, and its shell's before and after a breach.
    private readonly Dictionary<int, (IReadOnlyList<int> Cylinder, IReadOnlyList<int> Shell, IReadOnlyList<int> Turned)> _shieldBodies = [];

    /// <summary>How clients get the power cores aboard the Frigate, or null in a raid without them.</summary>
    public FrigateDeviceCatalog? FrigateCatalog { get; }

    // The power cores aboard the Frigate once it has come down, else null.
    private FrigateDeviceStates? LandedDevices => Frigate is { Devices: { } devices } && Frigate.Landed(WorldSeconds(Clock())) ? devices : null;

    /// <summary>The shields aboard the Frigate that can be in the way of something now.</summary>
    /// <param name="place">Where it is.</param>
    /// <param name="reach">How far it reaches from there, in centimetres.</param>
    /// <returns>Each of them that is near enough, with its placed bodies.</returns>
    internal IEnumerable<(int Shield, IReadOnlyList<int> Bodies)> StandingShields(Vector3D place, double reach)
    {
        if (LandedDevices is not { } devices || Collision is null)
        {
            yield break;
        }

        for (int shield = 0; shield < devices.Design.Shields.Count; shield++)
        {
            FrigateShieldState state = devices.Shield(shield);
            if (state.Destroyed || devices.StillToRise(shield) != default || (Double3.From(place) - Double3.From(devices.Cylinders[shield])).Length() > reach + ShieldExtent)
            {
                continue;
            }

            (IReadOnlyList<int> cylinder, IReadOnlyList<int> shell, IReadOnlyList<int> turned) = BodiesOf(devices, shield);
            if (cylinder.Count > 0)
            {
                yield return (shield, [.. cylinder, .. state.Breached ? turned : shell]);
            }
        }
    }

    /// <summary>A raider's blow lands on a shield aboard the Frigate.</summary>
    /// <param name="shield">Shield index.</param>
    /// <param name="damage">Its damage.</param>
    /// <param name="impact">Where it lands.</param>
    internal void StrikeShield(int shield, double damage, Vector3D impact)
    {
        if (LandedDevices is { } devices && (Double3.From(impact) - Double3.From(devices.Cylinders[shield])).Length() <= devices.Design.Shields[shield].MeleeReach)
        {
            _ = devices.Hurt(shield, damage, WorldSeconds(Clock()));
        }
    }

    // Whether the object a client hit, by its network id, is a shield aboard the Frigate.
    private bool IsShipShield(ulong actor) => FrigateCatalog?.FindShield(actor) is not null;

    // Makes the cores heard whose shields took damage.
    private void HearCores(double now, double world)
    {
        if (LandedDevices is not { } devices)
        {
            return;
        }

        for (int core = 0; core < devices.Cores.Count; core++)
        {
            if (devices.TakeNoise(core, world))
            {
                // The game has a loud noise of its own for this, whose reach is not known: a breached door's stands in for it.
                Arcs.HearWorldNoise(ArcWorldNoise.DoorBreach, devices.Cores[core], now);
            }
        }
    }

    // Lands a raider's bullet on the shield their client says it hit, if it landed on its cylinder. A client that reports pellets
    // does not say what of the shield they hit: there it is what is first in the shot's way.
    private void HurtShield(BulletHit hit)
    {
        if (LandedDevices is not { } devices || FrigateCatalog?.FindShield(hit.Actor) is not { } shield || hit.Shot is not { Damage: { Damage.Physical: > 0 } damage }
            || !(hit.Hit.Component.Guid == 0 ? MeetsCylinder(devices, shield, hit) : FrigateCatalog.IsCylinder(shield, hit.Hit.Component))
            || !IsAtCylinder(devices, shield, hit.ImpactPoint, WeakPointMargin))
        {
            return;
        }

        _ = devices.Hurt(shield, damage.Damage.Physical * Falloff(hit, damage), WorldSeconds(hit.At));
    }

    // Lands an ARC's bullet that hit the world on the shield there, if it hit its cylinder.
    private void HurtShield(ArcWeapon weapon, ArcBulletImpact impact)
    {
        if (LandedDevices is not { } devices)
        {
            return;
        }

        for (int shield = 0; shield < devices.Design.Shields.Count; shield++)
        {
            if (devices.Shield(shield).Destroyed || devices.StillToRise(shield) != default || !Collision!.Touches(BodiesOf(devices, shield).Cylinder, impact.Point, impact.Point, SurfaceTolerance))
            {
                continue;
            }

            _ = devices.Hurt(shield, weapon.Damage.Amount, WorldSeconds(Clock()));
            return;
        }
    }

    // Deals the damage of an explosion to the shields it reaches, as to a wall of ice.
    private void BlastShields(ArcExplosion explosion, Vector3D origin)
    {
        if (explosion.Area.ByExposure || LandedDevices is not { } devices)
        {
            return;
        }

        foreach ((int shield, IReadOnlyList<int> bodies) in StandingShields(origin, explosion.Area.Radius))
        {
            double share = BlastShare(explosion, origin, devices.Cylinders[shield], bodies);
            _ = devices.Hurt(shield, explosion.Damage.Where(damage => damage.Type != ArcDamageType.Blunt).Sum(damage => damage.Amount) * share, WorldSeconds(Clock()));
        }
    }

    // Whether a place is at the cylinder of a shield, which can be on its way up. Always, without its bodies to tell.
    private bool IsAtCylinder(FrigateDeviceStates devices, int shield, Vector3D place, double margin)
    {
        if (Collision is null || BodiesOf(devices, shield).Cylinder is not { Count: > 0 } bodies)
        {
            return true;
        }

        Vector3D there = (Double3.From(place) + Double3.From(devices.StillToRise(shield))).ToVector3D();
        return Collision.Touches(bodies, there, there, margin);
    }

    // Whether the cylinder of a shield is the first thing in the way of a shot. One on its way up is in no way: there the shot has to end at it.
    private bool MeetsCylinder(FrigateDeviceStates devices, int shield, BulletHit hit)
    {
        if (devices.StillToRise(shield) != default)
        {
            return IsAtCylinder(devices, shield, hit.ImpactPoint, SurfaceTolerance);
        }

        Double3 way = Double3.From(hit.TraceEnd) - Double3.From(hit.TraceStart);
        double length = way.Length();
        return length > 0
            && Collision?.Raycast(hit.TraceStart, way.Normalized().ToVector3(), length, GameCollisionChannels.PlayerTraceProjectile, CollisionComplexity.Complex) is { } met
            && Collision.ArrivalPart(met) is { Kind: DoorPartKind.Breakable } part && ((IArrivalParts)devices).Find(part.Actor) == devices.PartOf(shield);
    }

    private (IReadOnlyList<int> Cylinder, IReadOnlyList<int> Shell, IReadOnlyList<int> Turned) BodiesOf(FrigateDeviceStates devices, int shield)
    {
        int part = devices.PartOf(shield);
        if (!_shieldBodies.TryGetValue(part, out (IReadOnlyList<int>, IReadOnlyList<int>, IReadOnlyList<int>) bodies))
        {
            _shieldBodies[part] = bodies = (Bodies(DoorPartKind.Breakable), Bodies(DoorPartKind.ClosedLeaf), Bodies(DoorPartKind.OpenLeaf));
        }

        return bodies;

        IReadOnlyList<int> Bodies(DoorPartKind kind) => Collision?.PartsOf(devices, part, kind) ?? [];
    }
}
