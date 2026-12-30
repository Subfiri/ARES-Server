using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What burning ground is to clients: the class of its actor and how they are told of it.</summary>
/// <param name="ActorClass">Class whose replication layout the actor uses.</param>
/// <param name="ArchetypePath">Class default the actor spawns from.</param>
/// <param name="AddFlame">The call that tells clients of a flame.</param>
/// <param name="IsWorldItem">Whether it is a world item, which moves, collides, names the ARC and says why it is destroyed.</param>
/// <param name="PackageGuid">Static id of the package; the class default's comes two after it. Clear of the other static ranges.</param>
public sealed record ArcFireLook(string ActorClass, string ArchetypePath, string AddFlame, bool IsWorldItem, ulong PackageGuid)
{
    /// <summary>The fire a dead ARC leaves.</summary>
    public static ArcFireLook Patch { get; } = new(ArcFirePatches.ActorClass, ArcFirePatches.Archetype, ArcFirePatches.AddFlame, true, 0x3DC001);

    /// <summary>The ground a laser scorches.</summary>
    public static ArcFireLook Scorch { get; } = new(ArcScorches.ActorClass, ArcScorches.Archetype, ArcScorches.AddPlace, false, 0x3DC101);

    /// <summary>The fire an incendiary launcher round leaves (<c>BP_WItem_IncendiarySpread_Ascended</c>).</summary>
    public static ArcFireLook IncendiarySpreadAscended { get; } = new(
        IncendiaryFireSpread.ActorClass,
        IncendiaryFireSpread.IncendiarySpreadAscended.ArchetypePath,
        ArcFirePatches.AddFlame,
        true,
        0x3DC201);

    /// <summary>Static id of the class default the actor spawns from.</summary>
    public ulong Archetype => PackageGuid + 2;
}
