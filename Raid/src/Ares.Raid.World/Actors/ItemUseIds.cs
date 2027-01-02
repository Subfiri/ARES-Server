namespace Ares.Raid.World.Actors;

/// <summary>Numbers thrown grenades, placed mines and traps so damage and kills from one item count together.</summary>
public static class ItemUseIds
{
    private static long s_next;

    /// <summary>Returns the next unique positive number for a single thrown or placed item.</summary>
    /// <returns>A positive identifier unique across the process.</returns>
    public static long Next() => Interlocked.Increment(ref s_next);
}
