using System.Collections;
using System.Collections.Frozen;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;

namespace Ares.Raid.World.Collision;

/// <summary>
/// Which ice blocker placements are still standing in a <see cref="CollisionWorld"/>. Mirrors
/// <see cref="DoorCollision"/>: the blocker state is checked on demand so breaking or melting a wall
/// stops blocking queries immediately, and unaffected placements take a single bit-array check.
/// </summary>
public sealed class IceBlockerCollision
{
    private readonly FrozenDictionary<int, int> _byPlacement;
    private readonly BitArray _isBlocker;
    private readonly IceBlockerStates _states;

    /// <summary>Links ice blocker states to map collision placements.</summary>
    /// <param name="map">The map's static collision.</param>
    /// <param name="states">The raid's ice blocker states.</param>
    public IceBlockerCollision(MapCollision map, IceBlockerStates states)
        : this((map ?? throw new ArgumentNullException(nameof(map))).Placements.Length, states)
    {
    }

    /// <summary>Links ice blocker states to a placement array of known length.</summary>
    /// <param name="placementCount">Number of placements in the map's collision.</param>
    /// <param name="states">The raid's ice blocker states.</param>
    private IceBlockerCollision(int placementCount, IceBlockerStates states)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(placementCount);
        _states = states ?? throw new ArgumentNullException(nameof(states));
        _isBlocker = new BitArray(placementCount);

        Dictionary<int, int> byPlacement = [];
        for (int index = 0; index < states.Placements.Count; index++)
        {
            int placement = states.Placements[index].Placement;
            if (placement < 0 || placement >= placementCount)
            {
                continue;
            }

            if (byPlacement.TryAdd(placement, index))
            {
                _isBlocker[placement] = true;
            }
        }

        _byPlacement = byPlacement.ToFrozenDictionary();
    }

    /// <summary>
    /// The placed bodies of ice blockers that were broken or melted since the last call, by index in
    /// <see cref="MapCollision.Placements"/>.
    /// </summary>
    public IReadOnlyList<int> TakeGone() => _states.TakeGone();

    /// <summary>Whether a placed body is there: true for everything except cleared ice blockers.</summary>
    /// <param name="placement">Index in <see cref="MapCollision.Placements"/>.</param>
    /// <returns>False for a linked ice blocker that has been broken or melted.</returns>
    public bool Stands(int placement) =>
        placement < 0
        || placement >= _isBlocker.Length
        || !_isBlocker[placement]
        || _states.IsBlocking(_byPlacement[placement]);
}
