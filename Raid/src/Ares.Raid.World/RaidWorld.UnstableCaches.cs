using Ares.Raid.World.Actors;

namespace Ares.Raid.World;

/// <content>Ticking and detonation drain for Uncovered Caches (<c>AExplodingSimpleLootActivity</c>).</content>
public sealed partial class RaidWorld
{
    private readonly List<int> _explodedCaches = [];

    /// <summary>The active unstable loot cache states when configured for this raid, or null.</summary>
    public UnstableLootCacheStates? UnstableCaches { get; private set; }

    /// <summary>Attaches ticking/exploding loot cache states to this raid's <see cref="AdvanceShared"/> loop.</summary>
    /// <param name="caches">The cache state tracker initialized from <c>ExplodingSimpleLootActivityDefaults</c>.</param>
    public void ConfigureUnstableCaches(UnstableLootCacheStates caches)
    {
        ArgumentNullException.ThrowIfNull(caches);
        UnstableCaches = caches;
    }

    /// <summary>Returns and clears cache indices that detonated since the previous call.</summary>
    /// <returns>Detonated cache indices in detonation order.</returns>
    public IReadOnlyList<int> TakeExplodedCaches()
    {
        if (_explodedCaches.Count == 0)
        {
            return [];
        }

        List<int> drained = [.. _explodedCaches];
        _explodedCaches.Clear();
        return drained;
    }

    private void AdvanceUnstableCaches(double world)
    {
        if (UnstableCaches is not { } caches)
        {
            return;
        }

        caches.Tick(world);
        IReadOnlyList<int> detonated = caches.TakeDetonations();
        if (detonated.Count > 0)
        {
            _explodedCaches.AddRange(detonated);
        }
    }
}
