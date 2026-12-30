using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>Supported server-side gadgets with extracted definitions in <c>gadget-items.json</c>.</summary>
public enum GadgetKind
{
    /// <summary>Photoelectric Cloak (<c>DA_Item_ARCFriendifierGadgetV2</c>): suppresses ARC visual sight while active, grants its ability, and consumes activation and continuous energy.</summary>
    PhotoelectricCloak,

    /// <summary>Binoculars (<c>DA_Item_CommonBinoculars</c>): held gadget wired from <c>gadget-items.json</c> (activation cost 0, continuous cost 10/s).</summary>
    CommonBinoculars,

    /// <summary>Integrated Binoculars (<c>DA_Item_IntegratedBinoculars</c>): augment-integrated held gadget wired from <c>gadget-items.json</c> (activation cost 0, continuous cost 10/s).</summary>
    IntegratedBinoculars,
}

/// <summary>Server-side behavior definition for a supported gadget, derived from extracted game data.</summary>
/// <param name="TechnicalName">Verified technical name from <c>usable-items.json</c>.</param>
/// <param name="Kind">Which gadget behavior to apply.</param>
/// <param name="ActivationCost">Gadget power charged when the gadget switches on, on the 0–100 <see cref="Ares.Structs.Game.Movement.SnapHookParameters.PowerMaximum"/> scale.</param>
/// <param name="DrainPerSecond">Gadget power consumed per active second on the 0–100 <see cref="Ares.Structs.Game.Movement.SnapHookParameters.PowerMaximum"/> scale (0 for non-draining gadgets).</param>
/// <param name="SuppressesArcSight">Whether holding the gadget active suppresses ARC visual sight perception.</param>
/// <param name="GrantedAbility">Class path of the ability granted while active (<c>GrantedAbility</c>), or null when unset.</param>
/// <param name="UseDynamicActivationCost">Whether activation cost is computed dynamically by the item (<c>bUseDynamicActivationCost</c>). Does not make activation free.</param>
/// <param name="UseActivationDelay">Whether the switch-on cost is charged at the end of <paramref name="ActivationDelaySeconds"/> instead of at the start of the use (<c>bUseActivationDelay</c>).</param>
/// <param name="ActivationDelaySeconds">Seconds from the start of the use before anything drains; power keeps recharging until then, whatever <paramref name="UseActivationDelay"/> says (<c>ActivationDelay</c>).</param>
/// <param name="ShouldAutomaticallyConsumeActivationCost">Whether starting the gadget automatically charges <paramref name="ActivationCost"/> (<c>bShouldAutomaticallyConsumeActivationCost</c>).</param>
/// <param name="CancelAbilityOnStopUse">Whether stopping use cancels the active ability (<c>bCancelAbilityOnStopUse</c>).</param>
/// <param name="StopUsingItemWhenAbilityEnds">Whether ending the ability also stops using the item (<c>bStopUsingItemWhenAbilityEnds</c>).</param>
public sealed record GadgetDefinition(
    string TechnicalName,
    GadgetKind Kind,
    double ActivationCost,
    double DrainPerSecond,
    bool SuppressesArcSight,
    string? GrantedAbility = null,
    bool UseDynamicActivationCost = false,
    bool UseActivationDelay = false,
    double ActivationDelaySeconds = GadgetItemDefaults.ActivationDelay,
    bool ShouldAutomaticallyConsumeActivationCost = true,
    bool CancelAbilityOnStopUse = false,
    bool StopUsingItemWhenAbilityEnds = true);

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

    /// <summary>Technical name of the Binoculars in <c>usable-items.json</c>.</summary>
    public const string CommonBinocularsTechnicalName = "DA_Item_CommonBinoculars";

    /// <summary>Technical name of the Integrated Binoculars in <c>usable-items.json</c>.</summary>
    public const string IntegratedBinocularsTechnicalName = "DA_Item_IntegratedBinoculars";

    /// <summary>Supported gadget kinds keyed by verified technical name.</summary>
    public static IReadOnlyDictionary<string, GadgetKind> KindsByTechnicalName { get; } =
        new Dictionary<string, GadgetKind>(StringComparer.Ordinal)
        {
            [PhotoelectricCloakTechnicalName] = GadgetKind.PhotoelectricCloak,
            [CommonBinocularsTechnicalName] = GadgetKind.CommonBinoculars,
            [IntegratedBinocularsTechnicalName] = GadgetKind.IntegratedBinoculars,
        };
}
