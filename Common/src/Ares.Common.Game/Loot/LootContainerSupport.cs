namespace Ares.Common.Game.Loot;

/// <summary>
/// The loot container classes ARES does not serve yet. The game data lists every container class that decodes; a server
/// spawns and serves only the others.
/// </summary>
public static class LootContainerSupport
{
    /// <summary>Container classes ARES cannot serve yet, by class path, with what they need.</summary>
    public static IReadOnlyDictionary<string, string> Unsupported { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Whether ARES serves the container class at <paramref name="classPath"/>.</summary>
    public static bool IsSupported(string classPath) => !Unsupported.ContainsKey(classPath);
}
