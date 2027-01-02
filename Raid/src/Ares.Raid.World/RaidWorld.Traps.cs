using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The traps, flags and boxes raiders put down, and everything else they put down as time goes on.</content>
public sealed partial class RaidWorld
{
    /// <summary>The traps, flags and boxes raiders put down. Used on the game loop only.</summary>
    public WorldTraps Traps => field ??= new WorldTraps(GameData.Mines.Most, new TrapSurroundings(this), _traps);

    /// <summary>What clients are sent about the traps.</summary>
    public TrapBunches TrapBunches { get; }

    // Sets up a trap a raider put down.
    internal void PutDown(RaidPlayer player, PlacedTrap placed, double now) =>
        _ = Traps.Place(PlacedBy(player.Id, placed.Place.Location), placed.Trap, placed.Kind, placed.Place.Location, placed.Place.Rotation, WorldSeconds(now));

    // The trap a client names by its actor or by the interaction that disarms it.
    internal RaidTrap? TrapOf(ulong guid, bool interaction) =>
        TrapBunches.IndexOf(guid, interaction) is { } index && index < Traps.All.Count ? Traps.All[index] : null;

    // Moves on all that raiders put down.
    private void AdvancePutDown(double world)
    {
        Mines.Advance(world);
        AdvanceBarricades(world);
        PlacedZiplines.Advance(world);
        Traps.Advance(world);
    }

    // Lands a bullet that hit neither an ARC nor a player on the trap it hit, if it did.
    private void HitTrap(BulletHit hit)
    {
        if (TrapOf(hit.Actor, interaction: false) is { } trap && hit.Shot is { Damage: { Damage.Physical: > 0 } damage })
        {
            _ = Traps.Hit(trap.Index, damage.Damage.Physical * Falloff(hit, damage), hit.Shooter, WorldSeconds(hit.At));
        }
    }

    // The raid as the traps in it meet it.
    private sealed class TrapSurroundings(RaidWorld raid) : ITrapSurroundings
    {
        private readonly SightLines _sight = new(raid.Collision, raid.SightBlockers);

        public IReadOnlyList<MineVisitor> Near(Vector3D place, double reach, bool arcs)
        {
            Double3 from = Double3.From(place);
            return
            [
                .. raid.SensedPlayers().Where(player => player.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno)
                    .Select(player => new MineVisitor(raid.PlayerOf(player.Target)?.Id ?? 0, Middle(player), PlayerStartCapsule.Group.Radius,
                        ArcBlast.HalfHeight(PlayerStartCapsule.Group, player), ArcRoutes.Distance(default, player.Velocity)))
                    .Where(visitor => WorldMines.Distance(place, visitor) <= reach),
                .. arcs ? raid.Arcs.Bodies.SelectMany(arc => Parts(arc, from, reach)) : [],
            ];
        }

        public bool AreFriends(long owner, long other) => raid.AreFriends(owner, other);

        public bool Sees(Vector3D from, Vector3D to) => _sight.Clearness(from, to, 0) > 0;

        public double LaserLength(Vector3D from, Vector3D way, double longest)
        {
            Double3 along = Double3.From(way);
            double length = raid.Collision?.Raycast(from, along.ToVector3(), longest, CollisionChannel.WorldStatic, CollisionComplexity.Complex)?.Distance ?? longest;
            return raid.MeetBody(from, (Double3.From(from) + (along * length)).ToVector3D(), 0, new RoundShooter(0, 0, 0, from, false), foesOnly: false) is { } body
                ? ArcRoutes.Distance(from, body.Point)
                : length;
        }

        public void Take(RaidTrap trap, TrapEffect effect, Vector3D place, double world)
        {
            switch (effect)
            {
                case TrapEffect.Noise:
                    raid.Arcs.HearWorldNoise(ArcWorldNoise.Noisemaker, place, raid.Clock());
                    break;
                case TrapEffect.Flare:
                    _ = raid.Flares.Launch(place, raid.Clock(), RemoteFlares.TotalTime);
                    break;
                case TrapEffect.Shock or TrapEffect.Burst:
                    raid.Burst(trap, place);
                    break;
                case TrapEffect.Wave:
                    raid.Shove(trap.Owner.Id, place, Even(Deadlines.WaveReach, Deadlines.WaveForce), raid.GameData.Mines.PushesThroughWalls, arcs: false);
                    break;
                case TrapEffect.TakenBack:
                    raid.LeaveItem(trap.DisarmedBy ?? trap.Owner.Id, trap.Trap.TechnicalName, trap.Location, trap.Rotation, world);
                    break;
                default:
                    throw new InvalidOperationException($"A {trap.Kind} cannot do {effect}");
            }
        }

        // What of an ARC is near: the nearest of its parts, or the ball around one whose shapes are not known.
        private static IEnumerable<MineVisitor> Parts(ArcBlastBody arc, Double3 from, double reach)
        {
            double speed = ArcRoutes.Distance(default, arc.Velocity);
            MineVisitor[] near = arc.Hull is { } hull
                ? [.. hull.Within(from, reach).Select(part => new MineVisitor(null, part.Point.ToVector3D(), 0, 0, speed))]
                : [new MineVisitor(null, arc.Centre, arc.Radius, arc.Radius, speed)];
            return near.Where(visitor => WorldMines.Distance(from.ToVector3D(), visitor) <= reach).OrderBy(visitor => ArcRoutes.Distance(from.ToVector3D(), visitor.Centre)).Take(1);
        }
    }

    // What a trap does to those around a place.
    private void Burst(RaidTrap trap, Vector3D place)
    {
        if (trap.Trap.Blast is { Damage: { } damage } blast)
        {
            Hurt(trap.Owner, trap.Trap.TechnicalName, place, blast.Area, damage, blast.HurtsOwner, itemUseId: trap.ItemUseId);
        }

        if (trap.Trap.Blast is { Effects.Count: > 0 } shock)
        {
            Stun(trap.Owner.Id, place, shock);
        }

        if (trap.Trap.Push is { } push)
        {
            Shove(trap.Owner.Id, place, push, GameData.Mines.PushesThroughWalls);
        }

        if (trap.Kind == TrapKind.Grenade)
        {
            DropGrenade(trap, place);
        }
    }

    // The grenade in a trap falls out, from where it just does not touch what the trap is on, and goes off as one that was thrown.
    private void DropGrenade(RaidTrap trap, Vector3D place)
    {
        if (GameData.Items.Traits.Of(GameData.Data.Items.ByTechnicalName[trap.Trap.TechnicalName].UsableIndex).TrapGrenade is not { } grenade)
        {
            return;
        }

        double radius = Radius(grenade);
        Vector3D above = trap.Rotation.Rotate(new Vector3D(0, 0, radius + 1));
        _ = Grenades.Drop(trap.Owner, grenade, trap.Trap.TechnicalName, Sum(place, above), trap.Rotation, radius, WorldSeconds(Clock()));
    }

    // The item of something that was taken back lies in its place for anybody to take.
    private void LeaveItem(long by, string technicalName, Vector3D location, Rotator rotation, double world)
    {
        ushort item = checked((ushort)GameData.Data.Items.ByTechnicalName[technicalName].UsableIndex);
        Pickups.Leave(by, new ContainerItem(item, Guid.NewGuid(), 1, 1), location, rotation, world);
    }
}
