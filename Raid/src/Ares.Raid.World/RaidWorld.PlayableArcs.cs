using Ares.Raid.World.Enemies;

namespace Ares.Raid.World;

public sealed partial class RaidWorld
{
    /// <summary>
    /// Binds a player identifier to a living <see cref="WorldArc"/> for player-controlled possession.
    /// Does not alter normal player spawning or unpossessed ARC AI loops.
    /// </summary>
    /// <param name="playerId">The player identifier (must be non-zero).</param>
    /// <param name="arc">The ARC to possess.</param>
    /// <returns>The active <see cref="ArcPossession"/> binding, or null when refused.</returns>
    public ArcPossession? PossessArc(long playerId, WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return Arcs.Possess(arc, playerId, Clock());
    }

    /// <summary>Releases any ARC possession held by the given player.</summary>
    /// <param name="playerId">The player identifier.</param>
    /// <returns>True when an active binding was removed; otherwise false.</returns>
    public bool ReleaseArc(long playerId) => Arcs.ReleasePlayer(playerId);

    /// <summary>Releases any active possession binding on the given ARC.</summary>
    /// <param name="arc">The ARC to release.</param>
    /// <returns>True when an active binding was removed; otherwise false.</returns>
    public bool ReleaseArc(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return Arcs.Release(arc);
    }

    /// <summary>Returns the <see cref="WorldArc"/> currently possessed by the given player, if any.</summary>
    /// <param name="playerId">The player identifier.</param>
    /// <returns>The possessed ARC, or null when the player possesses none.</returns>
    public WorldArc? PossessedArc(long playerId)
    {
        if (Arcs.PossessionBy(playerId) is not { } possession)
        {
            return null;
        }

        WorldArc arc = Arcs.All[possession.ArcIndex];
        return arc.Destroyed ? null : arc;
    }

    /// <summary>Whether the given ARC is currently possessed by a player.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>True when actively possessed; otherwise false.</returns>
    public bool IsArcPossessed(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return Arcs.IsPossessed(arc);
    }

    /// <summary>Returns the player identifier currently possessing the given ARC, if any.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The possessing player's identifier, or null when unpossessed.</returns>
    public long? ArcPossessor(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return Arcs.PossessionOf(arc)?.PlayerId;
    }
}
