namespace Permadeath;

// Both DLLs compile this file, so they always agree on the settings and on what the raid sends.

/// <summary>The settings, from <c>settings.json</c>. A plugin has one file for both servers, so each half reads all of it.</summary>
/// <param name="LeavingCounts">Whether a player who surrenders or doesn't come back to a raid loses their raider too.</param>
/// <param name="KeepCosmetics">Whether the player keeps their cosmetics and their look.</param>
public sealed record Settings(bool LeavingCounts, bool KeepCosmetics);

/// <summary>What the raid tells Host about a player whose raider died.</summary>
/// <param name="Cause">What killed the raider.</param>
public sealed record Death(string Cause);
