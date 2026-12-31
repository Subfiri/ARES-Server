namespace Ares.Common.GameData;

/// <summary>Which maps of a game data directory a server loads, and how much of each.</summary>
/// <param name="Navigation">Whether to read the maps' navigation, which only a server that runs raids needs.</param>
public sealed record MapSelection(bool Navigation = true)
{
    /// <summary>Every raid map, whole. The map of the onboarding raid is only loaded by its name (<see cref="Only"/>).</summary>
    public static MapSelection All { get; } = new();

    /// <summary>World name of the only map to load, or null for no such limit.</summary>
    public string? World { get; init; }

    /// <summary>Names of the scenarios whose maps to load, in any case; empty for no such limit.</summary>
    public IReadOnlyList<string> Scenarios { get; init; } = [];

    /// <summary>One map, whole.</summary>
    /// <param name="worldName">The map's world name.</param>
    /// <returns>The selection.</returns>
    public static MapSelection Only(string worldName) => new() { World = worldName };

    /// <summary>The maps a server offers to players, without their navigation.</summary>
    /// <param name="scenarios">Names of the scenarios it offers; none for all of them.</param>
    /// <returns>The selection.</returns>
    public static MapSelection Offered(IReadOnlyList<string> scenarios) => new(Navigation: false) { Scenarios = scenarios };

    /// <summary>Whether a map is loaded.</summary>
    /// <param name="worldName">The map's world name.</param>
    /// <param name="scenario">Name of the scenario its raids run, or null when it is no raid map.</param>
    /// <returns>Whether it is.</returns>
    public bool Includes(string worldName, string? scenario) => (World is null || World == worldName)
        && (Scenarios.Count == 0 || Scenarios.Any(name => string.Equals(name, scenario, StringComparison.OrdinalIgnoreCase)));
}
