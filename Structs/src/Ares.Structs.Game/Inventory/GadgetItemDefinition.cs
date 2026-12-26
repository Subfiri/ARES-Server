namespace Ares.Structs.Game.Inventory;

/// <summary>
/// Server-relevant defaults extracted from a gadget item's Blueprint class (<c>UGadgetItem</c>).
/// </summary>
/// <param name="TechnicalName">The item's technical name.</param>
/// <param name="ItemClass">The item's Blueprint class path.</param>
/// <param name="ActivationCost">Cost charged when the gadget is switched on, on the 0–100 energy scale.</param>
/// <param name="ContinuousCost">Cost drained per second while the gadget stays active, on the 0–100 energy scale.</param>
/// <param name="GrantedAbility">Class path of the ability granted while active (<c>GrantedAbility</c>), or null when unset.</param>
public sealed record GadgetItemDefinition(
    string TechnicalName,
    string ItemClass,
    double ActivationCost,
    double ContinuousCost,
    string? GrantedAbility);
