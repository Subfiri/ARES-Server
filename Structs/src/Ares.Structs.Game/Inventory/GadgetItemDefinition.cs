namespace Ares.Structs.Game.Inventory;

/// <summary>
/// Server-relevant defaults extracted from a gadget item's Blueprint class (<c>UGadgetItem</c> and
/// <c>UGameplayAbilityItem</c>).
/// </summary>
/// <param name="TechnicalName">The item's technical name.</param>
/// <param name="ItemClass">The item's Blueprint class path.</param>
/// <param name="ActivationCost">Cost charged when the gadget is switched on, on the 0–100 energy scale.</param>
/// <param name="ContinuousCost">Cost drained per second while the gadget stays active, on the 0–100 energy scale.</param>
/// <param name="GrantedAbility">Class path of the ability granted while active (<c>GrantedAbility</c>), or null when unset.</param>
/// <param name="UseDynamicActivationCost">Whether activation cost is determined dynamically (<c>bUseDynamicActivationCost</c>).</param>
/// <param name="UseActivationDelay">Whether activation waits for <paramref name="ActivationDelay"/> seconds (<c>bUseActivationDelay</c>).</param>
/// <param name="ActivationDelay">Seconds to wait before activation completes when <paramref name="UseActivationDelay"/> is set (<c>ActivationDelay</c>).</param>
/// <param name="ShouldAutomaticallyConsumeActivationCost">Whether starting the gadget automatically charges <paramref name="ActivationCost"/> (<c>bShouldAutomaticallyConsumeActivationCost</c>).</param>
/// <param name="CancelAbilityOnStopUse">Whether stopping use cancels the active ability (<c>bCancelAbilityOnStopUse</c>).</param>
/// <param name="StopUsingItemWhenAbilityEnds">Whether ending the ability also stops using the item (<c>bStopUsingItemWhenAbilityEnds</c>).</param>
public sealed record GadgetItemDefinition(
    string TechnicalName,
    string ItemClass,
    double ActivationCost,
    double ContinuousCost,
    string? GrantedAbility,
    bool UseDynamicActivationCost = false,
    bool UseActivationDelay = false,
    double ActivationDelay = 0.35,
    bool ShouldAutomaticallyConsumeActivationCost = true,
    bool CancelAbilityOnStopUse = false,
    bool StopUsingItemWhenAbilityEnds = true);
