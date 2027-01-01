using System.Collections.Frozen;
using Ares.Structs.Game;

namespace Ares.Common.Game.Enemies;

/// <summary>
/// How far ARCs hear a gun, against one of ordinary loudness: each gun is tagged with how loud it is, and mods such as a
/// silencer change that by some decibels. Throwables are tagged the same way.
/// </summary>
public static class GunshotLoudness
{
    /// <summary>The reach of a gun of ordinary loudness: an ARC hears it from its own range for shots.</summary>
    public const double Ordinary = 1;

    /// <summary>The reach of a Noisemaker, which is louder than any gun.</summary>
    public const double Noisemaker = 36800 / OrdinaryRange;

    // How far the ordinary gun carries, in centimetres, and the decibels that make a noise carry ten times as far.
    private const double OrdinaryRange = 25000;
    private const double DecibelsPerDecade = 30;

    // How far each loudness carries, in centimetres.
    private static readonly FrozenDictionary<string, double> s_ranges = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        [GameNames.GunshotTags.Muffled] = 6300,
        [GameNames.GunshotTags.Light] = 20000,
        [GameNames.GunshotTags.Medium] = OrdinaryRange,
        [GameNames.GunshotTags.Heavy] = 31500,
        [GameNames.DetonationTags.Lure] = 6300,
        [GameNames.DetonationTags.Air] = 8000,
        [GameNames.DetonationTags.Emp] = 11600,
        [GameNames.DetonationTags.Small] = 23200,
        [GameNames.DetonationTags.Medium] = 31600,
        [GameNames.DetonationTags.Toy] = 36800,
        [GameNames.DetonationTags.Large] = 43000,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>How far a gun or a throwable carries against a gun of ordinary loudness.</summary>
    /// <param name="tag">Its loudness tag; an unknown one counts as ordinary.</param>
    /// <param name="decibels">What a gun's mods add to its loudness, negative for a silencer.</param>
    /// <returns>The factor on an ARC's hearing range for shots.</returns>
    public static double Reach(string tag, double decibels = 0) =>
        s_ranges.GetValueOrDefault(tag, OrdinaryRange) / OrdinaryRange * Math.Pow(10, decibels / DecibelsPerDecade);
}
