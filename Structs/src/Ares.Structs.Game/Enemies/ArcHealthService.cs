using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The component of every ARC that keeps the health of its parts (<c>UHealthService</c>). Clients read the health itself from
/// the ARC's blackboard; of a stun they only know what this component calls: they show the shock on each part named to them
/// until the same part is named again as free of it.
/// </summary>
public static class ArcHealthService
{
    /// <summary>Class whose calls the component has.</summary>
    public const string ComponentClass = ClassPaths.HealthService;

    /// <summary>Name of the component inside its ARC.</summary>
    public const string ComponentName = "HealthService";

    /// <summary>Export checksum of the component. Its own is not known; 0 makes the client skip the check.</summary>
    public const uint ExportChecksum = 0;

    /// <summary>The call that tells clients that a part is stunned, or no longer.</summary>
    public const string PartStunChanged = FunctionNames.PartStunStatusChangedMulticast;

    /// <summary>The parameters of <see cref="PartStunChanged"/>.</summary>
    /// <param name="part">The part's id.</param>
    /// <param name="stunned">Whether it is stunned.</param>
    /// <returns>The parameters by name.</returns>
    public static IReadOnlyDictionary<string, object?> PartStun(int part, bool stunned) =>
        new Dictionary<string, object?> { [PropertyNames.PartId] = part, [PropertyNames.IsStunned] = stunned };

    /// <summary>Whether a stun shows on a part: on a thruster or a leg that is no armor, and on the ARC's own <see cref="ArcClass.StunnedPartId"/>.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="part">The part.</param>
    /// <returns>True for one the client shows the shock on.</returns>
    public static bool ShowsStun(ArcClass arc, ArcDamagePart part)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(part);
        return part.PartId == arc.StunnedPartId || ((Has(GameNames.ArcPartTags.Thruster) || Has(GameNames.ArcPartTags.Leg)) && !Has(GameNames.ArcPartTags.Armor));

        bool Has(string tag) => part.Tags.Any(held => held.StartsWith(tag, StringComparison.Ordinal) && (held.Length == tag.Length || held[tag.Length] == '.'));
    }
}
