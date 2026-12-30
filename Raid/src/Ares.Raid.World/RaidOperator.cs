using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <summary>
/// Operator commands acting on a whole raid: its ARCs, its timer and its Frigate. Those acting on one player are in <see cref="PlayerChannels"/>.
/// Called on the game loop only.
/// </summary>
/// <param name="raid">The raid.</param>
public sealed class RaidOperator(RaidWorld raid)
{
    /// <summary>
    /// Spawns an ARC at one of the map's spawners (see <see cref="WorldArcs.Spawn(ArcClass, ArcSpawner, IReadOnlyList{SplinePathPlacement}, IArcMovement, Collision.CollisionWorld?, int)"/>):
    /// it flies the spawner's route, or roams around the spawner when it rolls.
    /// </summary>
    /// <param name="type">The ARC.</param>
    /// <param name="spawner">The spawner's id, ignoring case.</param>
    /// <param name="arc">The spawned ARC.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal SpawnArcAt(ArcClass type, string spawner, out WorldArc? arc)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(spawner);
        arc = null;
        RaidGameData data = raid.GameData;
        if (data.ArcSpawners.FirstOrDefault(item => item.Id.Equals(spawner, StringComparison.OrdinalIgnoreCase)) is not { } found)
        {
            return AdminRefusal.NoSuchSpawner;
        }

        if (!found.EnemyTypes.Contains(type.EnemyType, StringComparer.Ordinal))
        {
            return AdminRefusal.SpawnerLacksArc;
        }

        arc = raid.Arcs.Spawn(type, found, data.Map.SplinePaths, data.ArcPopulation.MovementOf(type)!, raid.Collision, unchecked((raid.Seed * 31) + raid.Arcs.All.Count));
        return arc is null ? AdminRefusal.NoArcIds : AdminRefusal.None;
    }

    /// <summary>Despawns every ARC of the raid.</summary>
    /// <returns>How many ARCs were despawned.</returns>
    public int DespawnArcs() => raid.Arcs.DespawnAll();

    /// <summary>Breaks one part of an ARC (see <see cref="WorldArcs.Break"/>).</summary>
    /// <param name="index">The ARC's number.</param>
    /// <param name="part">The part: a bone name or a part id.</param>
    /// <param name="partId">The broken part's id.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal BreakArcPart(int index, string part, out int partId)
    {
        ArgumentNullException.ThrowIfNull(part);
        partId = -1;
        if (Arc(raid, index) is not { } arc)
        {
            return AdminRefusal.NoSuchArc;
        }

        partId = raid.Arcs.Break(arc, part) ?? -1;
        return partId < 0 ? AdminRefusal.ArcUndamaged : AdminRefusal.None;
    }

    /// <summary>Kills an ARC (see <see cref="WorldArcs.Kill"/>).</summary>
    /// <param name="index">The ARC's number.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal KillArc(int index) =>
        Arc(raid, index) is not { } arc ? AdminRefusal.NoSuchArc : raid.Arcs.Kill(arc) ? AdminRefusal.None : AdminRefusal.ArcUndamaged;

    /// <summary>
    /// Holds an ARC at an alertness, targeting a player's character, or releases it (see <see cref="WorldArcs.ForceAlertness"/>).
    /// </summary>
    /// <param name="index">The ARC's number.</param>
    /// <param name="alertness">The alertness (<see cref="ArcAiState.Idle"/>, <see cref="ArcAiState.Alert"/> or <see cref="ArcAiState.Combat"/>); null releases it.</param>
    /// <param name="target">The player it targets, or null for none.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal ForceArcAlertness(int index, int? alertness, PlayerChannels? target)
    {
        if (Arc(raid, index) is not { } arc)
        {
            return AdminRefusal.NoSuchArc;
        }

        ArcForcedAlertness? forced = alertness is { } held ? new ArcForcedAlertness(held, target is null ? 0 : raid.State.FindPlayer(target.UserId)?.AiTarget ?? 0) : null;
        return raid.Arcs.ForceAlertness(arc, forced) ? AdminRefusal.None : AdminRefusal.ArcWrecked;
    }

    /// <summary>
    /// Lifts an ARC up, along the way it faces and back again (see <see cref="WorldArcs.Lift"/>), to try out what standing on
    /// something that moves is like.
    /// </summary>
    /// <param name="index">The ARC's number.</param>
    /// <param name="order">How far and how fast.</param>
    /// <param name="flight">The flight.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal LiftArc(int index, ArcLiftOrder order, out ArcLiftFlight flight)
    {
        ArgumentNullException.ThrowIfNull(order);
        flight = default;
        if (Arc(raid, index) is not { } arc)
        {
            return AdminRefusal.NoSuchArc;
        }

        if (raid.Arcs.Lift(arc, order, raid.Clock()) is not { } started)
        {
            return raid.Arcs.IsWreck(arc) ? AdminRefusal.ArcWrecked : AdminRefusal.ArcLifted;
        }

        flight = started;
        return AdminRefusal.None;
    }

    /// <summary>Sets the time left in the raid.</summary>
    /// <param name="seconds">Seconds left, as players see them.</param>
    /// <returns>Whether the raid can have that much time left; nothing changes when it cannot.</returns>
    public bool SetTimeLeft(double seconds) => raid.Timer.SetDisplayedTimeLeft(raid.Clock(), seconds);

    /// <summary>Holds the controls of the Frigate's central core that no raider is at, while a raider is at one (<see cref="FrigateRisingCoreState.OperatorHelps"/>).</summary>
    /// <param name="holds">Whether to, or to stop it.</param>
    /// <returns>False in a raid without that core.</returns>
    public bool HoldFrigateControls(bool holds)
    {
        if (raid.Frigate?.Devices?.RisingCore is not { } core)
        {
            return false;
        }

        core.OperatorHelps = holds;
        return true;
    }

    /// <summary>Most seconds the raid can have left, as players see them.</summary>
    public double LongestTimeLeft => raid.Timer.Length - raid.Timer.GracePeriod;

    // An ARC of a raid by its number; null when there is none or it was despawned.
    internal static WorldArc? Arc(RaidWorld raid, int index) => index >= 0 && index < raid.Arcs.All.Count && !raid.Arcs.All[index].Destroyed ? raid.Arcs.All[index] : null;
}
