namespace Ares.Raid.World.Inventory;

/// <summary>Supported server-side gadgets with extracted definitions in <c>gadget-items.json</c>.</summary>
public enum GadgetKind
{
    /// <summary>Photoelectric Cloak (<c>DA_Item_ARCFriendifierGadgetV2</c>): suppresses ARC visual sight while active, grants its ability, and consumes activation and continuous energy.</summary>
    PhotoelectricCloak,
}

/// <summary>Server-side behavior definition for a supported gadget, derived from extracted game data.</summary>
/// <param name="TechnicalName">Verified technical name from <c>usable-items.json</c>.</param>
/// <param name="Kind">Which gadget behavior to apply.</param>
/// <param name="ActivationCost">Durability fraction charged when the gadget switches on.</param>
/// <param name="DrainPerSecond">Durability fraction consumed per active second (0 for non-draining gadgets).</param>
/// <param name="SuppressesArcSight">Whether holding the gadget active suppresses ARC visual sight perception.</param>
/// <param name="GrantedAbility">Class path of the ability granted while active (<c>GrantedAbility</c>), or null when unset.</param>
public sealed record GadgetDefinition(
    string TechnicalName,
    GadgetKind Kind,
    double ActivationCost,
    double DrainPerSecond,
    bool SuppressesArcSight,
    string? GrantedAbility = null);

/// <summary>Server-tracked activation state of the currently active gadget.</summary>
/// <param name="Item">Inventory identity of the gadget in the quick-use belt.</param>
/// <param name="Asset">Usable index of the gadget.</param>
/// <param name="Kind">Gadget behavior kind.</param>
/// <param name="StartedAtFrame">Input frame on which activation started.</param>
/// <param name="Active">Whether the gadget is currently active.</param>
/// <param name="GrantedAbility">Class path of the ability granted while active, or null when unset.</param>
public readonly record struct ActiveGadgetState(
    Guid Item,
    ushort Asset,
    GadgetKind Kind,
    uint StartedAtFrame,
    bool Active,
    string? GrantedAbility = null);

/// <summary>
/// Registry of gadgets with clean server-side hooks that require no uncaptured client RPCs.
/// Energy costs (<c>ActivationCost</c> and <c>ContinuousCost</c>) and <c>GrantedAbility</c> come from
/// extracted game data (<c>gadget-items.json</c>) rather than hardcoded defaults.
/// </summary>
public static class GadgetCatalog
{
    /// <summary>Technical name of the Photoelectric Cloak in <c>usable-items.json</c>.</summary>
    public const string PhotoelectricCloakTechnicalName = "DA_Item_ARCFriendifierGadgetV2";

    /// <summary>Maximum gadget energy on the blueprint's scale (used to convert costs to durability fractions).</summary>
    public const double MaxEnergy = 100.0;

    /// <summary>Supported gadget kinds keyed by verified technical name.</summary>
    public static IReadOnlyDictionary<string, GadgetKind> KindsByTechnicalName { get; } =
        new Dictionary<string, GadgetKind>(StringComparer.Ordinal)
        {
            [PhotoelectricCloakTechnicalName] = GadgetKind.PhotoelectricCloak,
        };
}
