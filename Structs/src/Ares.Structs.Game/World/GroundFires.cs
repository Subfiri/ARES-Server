using System.Text.Json.Serialization;

namespace Ares.Structs.Game.World;

/// <summary>
/// A kind of fire on the ground, as its class defines it (<c>APhysicsSpreadEffectWorldItem</c>). It throws small balls all around. One
/// that touches something far enough from the flames there are becomes a flame itself, and one that lands nearer rolls on.
/// </summary>
/// <param name="FireClass">Class path.</param>
/// <param name="MaxFlames">How many balls it throws, and so the most flames it has (<c>MaxParticles</c>).</param>
/// <param name="Seconds">How long it burns (<c>Lifetime</c>).</param>
/// <param name="FlameRadius">Radius within which a flame burns, in centimetres (<c>InstanceRadius</c>).</param>
/// <param name="BurnInterval">Time between two moments it sets whoever is in it on fire, in seconds (<c>ApplyGameplayEffectTickRate</c>).</param>
/// <param name="MinThrowSpeed">Slowest a ball is thrown, in centimetres per second (<c>SpreadSpawnSpeed</c>).</param>
/// <param name="MaxThrowSpeed">Fastest a ball is thrown, in centimetres per second (<c>SpreadSpawnSpeed</c>).</param>
/// <param name="MinRollSpeed">Slowest a ball rolls on once it touched the ground, in centimetres per second (<c>MinSpeed</c>).</param>
/// <param name="Effect">Class path of the burn it sets others on fire with, unless what left it has one of its own; null for none (<c>GameplayEffect</c>).</param>
public sealed record GroundFireDefinition(
    string FireClass,
    int MaxFlames,
    double Seconds,
    double FlameRadius,
    double BurnInterval,
    double MinThrowSpeed,
    double MaxThrowSpeed,
    double MinRollSpeed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Effect);

/// <summary>How the fires on the ground (<see cref="GroundFireDefinition"/>) burn an ARC, and what every one of them shares.</summary>
public static class GroundFires
{
    /// <summary>Least distance between two flames of a fire, in centimetres.</summary>
    public const double Spacing = 130;

    // Each flame after the first adds half as much as the first, up to four flames' worth.
    private const double MoreFlames = 0.5;
    private const double MostFlames = 4;

    /// <summary>
    /// What an ARC takes of a fire's burn, spread over its parts: each flame shares its own out evenly among the parts it touches, and
    /// the more flames touch the ARC, the more it takes in all.
    /// </summary>
    /// <param name="flames">The ids of the parts each flame touches; flames that touch none count for nothing.</param>
    /// <returns>The share of each part that takes any, by its id.</returns>
    public static IReadOnlyDictionary<int, double> Shares(IEnumerable<IReadOnlyCollection<int>> flames)
    {
        ArgumentNullException.ThrowIfNull(flames);
        Dictionary<int, double> shares = [];
        int touching = 0;
        foreach (IReadOnlyCollection<int> parts in flames.Where(parts => parts.Count > 0))
        {
            touching++;
            foreach (int part in parts)
            {
                shares[part] = shares.GetValueOrDefault(part) + (1.0 / parts.Count);
            }
        }

        double kept = touching > 1 ? Math.Min(1 + ((touching - 1) * MoreFlames), MostFlames) / touching : 1;
        return shares.ToDictionary(share => share.Key, share => share.Value * kept);
    }
}
