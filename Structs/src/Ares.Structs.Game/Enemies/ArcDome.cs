using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The component of an ARC that shields itself with a dome (<c>UProjectileDeflectService</c>). The client makes the dome from
/// the ARC's own class once it is told that it is up, and stops there what its player fires from outside.
/// </summary>
public static class ArcDome
{
    /// <summary>Class whose replication layout the component uses.</summary>
    public const string ComponentClass = ClassPaths.ProjectileDeflectService;

    /// <summary>Name of the component inside its ARC.</summary>
    public const string ComponentName = "ProjectileDeflectService";

    /// <summary>Network checksum of the component's class, given with its export.</summary>
    public const uint ExportChecksum = 48054884;

    /// <summary>The call that tells clients where the dome stopped a shot.</summary>
    public const string Deflected = FunctionNames.MulticastOnDeflect;

    /// <summary>The component replicates.</summary>
    public const string Replicates = PropertyNames.Replicates;

    /// <summary>The member that says whether the dome is up.</summary>
    public const string IsUp = $"{PropertyNames.LatestData}.{PropertyNames.Active}";

    /// <summary>The member that says how many hits it takes: all for a dome that nothing breaks, none once it went down.</summary>
    public const string Hits = $"{PropertyNames.LatestData}.{PropertyNames.Buffer}";

    /// <summary>The member that says for how long it is up, in seconds.</summary>
    public const string Duration = $"{PropertyNames.LatestData}.{PropertyNames.ShieldDuration}";

    /// <summary>The member that says whether it went down because hits broke it, which looks different.</summary>
    public const string Broke = $"{PropertyNames.LatestData}.{PropertyNames.WasDeactivatedFromBreaking}";

    /// <summary>How many hits a dome takes (<c>MaxBuffer</c>) that nothing breaks, which is only shown.</summary>
    public const double MostHits = 10;

    /// <summary>The parameters of <see cref="Deflected"/>.</summary>
    /// <param name="location">Where the dome stopped the shot, in world centimetres.</param>
    /// <returns>The parameters by name.</returns>
    public static IReadOnlyDictionary<string, object?> DeflectedAt(Vector3D location) =>
        new Dictionary<string, object?> { [PropertyNames.QuantizedImpactLocation] = location };
}
