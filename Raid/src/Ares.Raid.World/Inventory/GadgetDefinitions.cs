namespace Ares.Raid.World.Inventory;

/// <summary>Supported server-side gadgets with verified definitions in <c>usable-items.json</c>.</summary>
public enum GadgetKind
{
    /// <summary>Photoelectric Cloak (<c>DA_Item_ARCFriendifierGadgetV2</c>): suppresses ARC visual sight while active and drains durability.</summary>
    PhotoelectricCloak,

    /// <summary>Binoculars (<c>DA_Item_CommonBinoculars</c>): hold/active state only; zoom overlay is client-visual.</summary>
    Binoculars,

    /// <summary>Integrated Binoculars (<c>DA_Item_IntegratedBinoculars</c>): hold/active state only; zoom overlay is client-visual.</summary>
    IntegratedBinoculars,
}

/// <summary>Server-side behavior definition for a supported gadget.</summary>
/// <param name="TechnicalName">Verified technical name from <c>usable-items.json</c>.</param>
/// <param name="Kind">Which gadget behavior to apply.</param>
/// <param name="DrainPerSecond">Durability fraction consumed per active second (0 for non-draining gadgets).</param>
/// <param name="SuppressesArcSight">Whether holding the gadget active suppresses ARC visual sight perception.</param>
public sealed record GadgetDefinition(string TechnicalName, GadgetKind Kind, double DrainPerSecond, bool SuppressesArcSight);

/// <summary>Server-tracked activation state of the currently active gadget.</summary>
/// <param name="Item">Inventory identity of the gadget in the quick-use belt.</param>
/// <param name="Asset">Usable index of the gadget.</param>
/// <param name="Kind">Gadget behavior kind.</param>
/// <param name="StartedAtFrame">Input frame on which activation started.</param>
/// <param name="Active">Whether the gadget is currently active.</param>
public readonly record struct ActiveGadgetState(Guid Item, ushort Asset, GadgetKind Kind, uint StartedAtFrame, bool Active);

/// <summary>
/// Registry of gadgets with clean server-side hooks that require no uncaptured client RPCs.
/// <para>
/// Explicitly deferred:
/// <list type="bullet">
/// <item><description><c>Noisemaker</c>: already covered as a deployable in PR #18 (<c>pr/deployables-traps</c>).</description></item>
/// <item><description>Instruments (<c>AcousticGuitar</c>, <c>Banjo</c>, <c>Flute</c>/Recorder, <c>Harmonica</c>, <c>Shaker</c>): purely client-visual/audio.</description></item>
/// <item><description>Cameras (<c>BasicCamera</c>, <c>Camera</c>): purely client-visual capture tools.</description></item>
/// <item><description>Detectors (<c>MetalDetector_01</c>, <c>MetalDetector_02</c>): no extracted range/detection parameters or feedback RPCs.</description></item>
/// <item><description>Traversal (<c>GrapplingHook</c>, <c>PoweredDescender</c>, <c>TetherGun</c>): uncaptured movement/cable RPCs (<c>SnapHook</c> already works).</description></item>
/// <item><description><c>Flame Spray</c> (<c>DA_Item_SprayCan_Fire</c>): no extracted cone/damage/duration parameters in <c>gamedata-fresh</c>.</description></item>
/// </list>
/// </para>
/// </summary>
public static class GadgetCatalog
{
    /// <summary>Technical name of the Photoelectric Cloak in <c>usable-items.json</c>.</summary>
    public const string PhotoelectricCloakTechnicalName = "DA_Item_ARCFriendifierGadgetV2";

    /// <summary>Technical name of the Binoculars in <c>usable-items.json</c>.</summary>
    public const string BinocularsTechnicalName = "DA_Item_CommonBinoculars";

    /// <summary>Technical name of the Integrated Binoculars in <c>usable-items.json</c>.</summary>
    public const string IntegratedBinocularsTechnicalName = "DA_Item_IntegratedBinoculars";

    /// <summary>
    /// Default durability drain per second for the Photoelectric Cloak (full bar in 20 seconds).
    /// No gadget-specific JSON table exists in <c>gamedata-fresh</c>, so this is a documented server default.
    /// </summary>
    public const double DefaultCloakDrainPerSecond = 0.05;

    /// <summary>Supported gadget definitions keyed by verified technical name.</summary>
    public static IReadOnlyDictionary<string, GadgetDefinition> ByTechnicalName { get; } =
        new Dictionary<string, GadgetDefinition>(StringComparer.Ordinal)
        {
            [PhotoelectricCloakTechnicalName] = new(PhotoelectricCloakTechnicalName, GadgetKind.PhotoelectricCloak, DefaultCloakDrainPerSecond, SuppressesArcSight: true),
            [BinocularsTechnicalName] = new(BinocularsTechnicalName, GadgetKind.Binoculars, DrainPerSecond: 0, SuppressesArcSight: false),
            [IntegratedBinocularsTechnicalName] = new(IntegratedBinocularsTechnicalName, GadgetKind.IntegratedBinoculars, DrainPerSecond: 0, SuppressesArcSight: false),
        };
}
