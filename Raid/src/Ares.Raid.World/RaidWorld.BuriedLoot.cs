using Ares.Raid.World.Actors;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The loot that lies buried, and what comes up with it.</content>
public sealed partial class RaidWorld
{
    // Turns the raid's seed into the seed of the traps, so that they draw apart from everything else.
    private const int TrapSeedSalt = 0x54524150;

    // How high above the ground the single item of a buried container and an ARC that comes with one start, in centimetres.
    private const double ComesUpAt = 60;

    private readonly Random _traps;

    /// <summary>The buried containers. Used on the game loop only.</summary>
    public BuriedLootStates Buried { get; }

    /// <summary>The mines that came up with buried loot. Used on the game loop only.</summary>
    public BuriedMines BuriedMines { get; }

    /// <summary>What clients are sent about those mines.</summary>
    internal BuriedMineBunches BuriedMineBunches { get; }

    // Digs up what raiders are through with, and runs the mines. A container that gives one item lays it on the ground.
    private void AdvanceBuriedLoot(double world)
    {
        Buried.Advance(world);
        while (Buried.TryTakeDug(out LootContainer? container, out long digger))
        {
            if (container.GivesOneItem)
            {
                foreach (ContainerItem item in LootStates.Items(container.Index).OfType<ContainerItem>())
                {
                    Pickups.Spawn(digger, item, new PickupRelease(container.Location, ComesUpAt, container.Rotation.Yaw), world);
                }

                LootStates.Store(container.Index, new ContainerItem?[container.Class.SlotCount]);
            }

            SpringTrap(container, world);
        }

        BuriedMines.Advance(world, MineVisitors);
        while (BuriedMines.TryTakeBlast(out BuriedMine? mine))
        {
            StepOnMine kind = BuriedMines.Mine!;
            Vector3D offset = mine.Rotation.Rotate(kind.BlastOffset);
            Vector3D origin = new(mine.Location.X + offset.X, mine.Location.Y + offset.Y, mine.Location.Z + offset.Z);

            // Nobody put it there.
            Hurt(new RoundShooter(0, 0, 0, origin, true), "buried mine", origin, kind.Blast, kind.Damage, hurtsOwner: true);
        }
    }

    // By chance something comes up with what was dug up: an ARC or a mine. That the loot is there as well is a guess.
    private void SpringTrap(LootContainer container, double world)
    {
        BuriedContainer buried = container.Buried!;
        if (buried.Traps.IsEmpty || _traps.NextDouble() >= buried.TrapChance)
        {
            return;
        }

        BuriedTrap trap = buried.Traps[^1];
        double roll = _traps.NextDouble() * buried.Traps.Sum(candidate => candidate.Weight);
        foreach (BuriedTrap candidate in buried.Traps)
        {
            if (roll < candidate.Weight)
            {
                trap = candidate;
                break;
            }

            roll -= candidate.Weight;
        }

        if (trap.Enemy is null)
        {
            BuriedMines.Lay(container.Location, container.Rotation, world);
        }
        else if (GameData.ArcBuilds.Keys.FirstOrDefault(known => known.EnemyType == trap.Enemy) is { } arc)
        {
            Arcs.Spawn(arc, container.Location with { Z = container.Location.Z + ComesUpAt }, container.Rotation);
        }
    }

    // Lands a bullet on the mine from buried loot it hit, if it did.
    private void HitBuriedMine(BulletHit hit)
    {
        if (BuriedMineBunches.IndexOf(hit.Actor, interaction: false) is { } mine && hit.Shot is { Damage: { Damage.Physical: > 0 } damage })
        {
            BuriedMines.Hit(mine, damage.Damage.Physical * Falloff(hit, damage), WorldSeconds(hit.At));
        }
    }
}
