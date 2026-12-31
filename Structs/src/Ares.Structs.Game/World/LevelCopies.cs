using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>
/// A level that is not part of its map: the server loads a copy of it for a player and tells that player's client to load
/// the same one. What the map's tables list from it is where this copy puts it, not where the level itself does.
/// </summary>
/// <param name="Package">The level's package, by which the tables name the level.</param>
/// <param name="WorldName">Name of the world in it, which its persistent level and actors are in.</param>
/// <param name="InstanceName">Name of the copy, which stands for the last segment of the level's package on both sides.</param>
/// <param name="Location">Where the copy's origin is in the world, in centimetres; a copy is never turned.</param>
public sealed record LevelCopy(string Package, string WorldName, string InstanceName, Vector3D Location);

/// <summary>
/// How the server lays out the copies of a map that gives every player their own (<c>UPioneerDynamicLevelManager</c>): on a
/// square grid high above the map, each of a level with what never changes and one with what does.
/// </summary>
public static class LevelCopies
{
    /// <summary>How many places the onboarding raid has (<c>APioneerGameModeOnboarding.NumLevelInstances</c>).</summary>
    public const int OnboardingPlaces = 25;

    /// <summary>The place the first player gets on a map with <see cref="OnboardingPlaces"/>: the last is handed out first.</summary>
    public const int FirstOnboardingPlace = OnboardingPlaces - 1;

    /// <summary>Member of the game mode's class default that names the level with what never changes.</summary>
    public const string StaticWorldMember = "InstanceStaticWorld";

    /// <summary>Member of the game mode's class default that names the level with what raiders use and fight.</summary>
    public const string DynamicWorldMember = "InstanceDynamicWorld";

    // Distance between two places, also their height above the map, in centimetres.
    private const double Extent = 100000;

    private const string NamePrefix = "Instance_";

    /// <summary>Where the copies of a place are.</summary>
    /// <param name="place">The place, from 0.</param>
    /// <param name="places">How many places the map has.</param>
    /// <returns>The location of their origin, in centimetres.</returns>
    public static Vector3D Location(int place, int places)
    {
        int side = (int)Math.Ceiling(Math.Sqrt(places));
        double first = (Extent / 2) - (Extent * side / 2);
        int row = place / side;
        return new Vector3D((Extent * row) + first, (Extent * (place % side)) + first, Extent + (Extent / 2));
    }

    /// <summary>Name of a place's copy of the level with what never changes.</summary>
    /// <param name="place">The place, from 0.</param>
    /// <returns>The name.</returns>
    public static string StaticName(int place) => FormattableString.Invariant($"{NamePrefix}{2 * place}");

    /// <summary>Name of a place's copy of the level with what raiders use and fight.</summary>
    /// <param name="place">The place, from 0.</param>
    /// <returns>The name.</returns>
    public static string DynamicName(int place) => FormattableString.Invariant($"{NamePrefix}{(2 * place) + 1}");
}
