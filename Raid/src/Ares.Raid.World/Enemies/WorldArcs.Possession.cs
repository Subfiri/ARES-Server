namespace Ares.Raid.World.Enemies;

/// <summary>Active binding between a player identifier and a possessed <see cref="WorldArc"/>.</summary>
/// <param name="PlayerId">The possessing player's identifier.</param>
/// <param name="ArcIndex">Index of the possessed ARC in <see cref="WorldArcs.All"/>.</param>
/// <param name="ArcGuid">Network guid of the possessed ARC actor.</param>
/// <param name="StartedAt">Raid clock reading when possession began, in seconds.</param>
public sealed record ArcPossession(long PlayerId, int ArcIndex, ulong ArcGuid, double StartedAt);

public sealed partial class WorldArcs
{
    private readonly Dictionary<int, ArcPossession> _possessionsByArc = [];
    private readonly Dictionary<long, int> _possessionsByPlayer = [];

    /// <summary>All active ARC possession bindings.</summary>
    public IReadOnlyCollection<ArcPossession> Possessions => [.. _possessionsByArc.Values];

    /// <summary>
    /// Binds a player identifier to a living ARC for player-controlled possession.
    /// Returns the existing binding if the same player already possesses the same ARC.
    /// Returns null if the ARC is destroyed, already possessed by another player, or the player already possesses a different ARC.
    /// </summary>
    /// <param name="arc">The ARC to possess.</param>
    /// <param name="playerId">The player identifier (must be non-zero).</param>
    /// <param name="now">Raid clock reading, in seconds.</param>
    /// <returns>The active <see cref="ArcPossession"/> binding, or null when possession is refused.</returns>
    public ArcPossession? Possess(WorldArc arc, long playerId, double now)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (playerId == 0 || arc.Index < 0 || arc.Index >= _arcs.Count || _arcs[arc.Index].Destroyed)
        {
            return null;
        }

        if (_possessionsByArc.TryGetValue(arc.Index, out ArcPossession? existing))
        {
            return existing.PlayerId == playerId ? existing : null;
        }

        if (_possessionsByPlayer.ContainsKey(playerId))
        {
            return null;
        }

        ArcPossession possession = new(playerId, arc.Index, arc.Guid, now);
        _possessionsByArc.Add(arc.Index, possession);
        _possessionsByPlayer.Add(playerId, arc.Index);
        return possession;
    }

    /// <summary>Releases any active possession binding on the given ARC.</summary>
    /// <param name="arc">The ARC to release.</param>
    /// <returns>True when an active binding was removed; otherwise false.</returns>
    public bool Release(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (!_possessionsByArc.Remove(arc.Index, out ArcPossession? removed))
        {
            return false;
        }

        _possessionsByPlayer.Remove(removed.PlayerId);
        return true;
    }

    /// <summary>Releases any active ARC possession held by the given player.</summary>
    /// <param name="playerId">The player identifier.</param>
    /// <returns>True when an active binding was removed; otherwise false.</returns>
    public bool ReleasePlayer(long playerId)
    {
        if (!_possessionsByPlayer.Remove(playerId, out int arcIndex))
        {
            return false;
        }

        _possessionsByArc.Remove(arcIndex);
        return true;
    }

    /// <summary>Returns the active possession binding for the given ARC, if any.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The binding, or null when unpossessed.</returns>
    public ArcPossession? PossessionOf(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _possessionsByArc.GetValueOrDefault(arc.Index);
    }

    /// <summary>Returns the active possession binding held by the given player, if any.</summary>
    /// <param name="playerId">The player identifier.</param>
    /// <returns>The binding, or null when the player possesses no ARC.</returns>
    public ArcPossession? PossessionBy(long playerId)
    {
        if (!_possessionsByPlayer.TryGetValue(playerId, out int arcIndex))
        {
            return null;
        }

        return _possessionsByArc.GetValueOrDefault(arcIndex);
    }

    /// <summary>Whether the given ARC is currently possessed by a player.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>True when actively possessed; otherwise false.</returns>
    public bool IsPossessed(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _possessionsByArc.ContainsKey(arc.Index);
    }
}
