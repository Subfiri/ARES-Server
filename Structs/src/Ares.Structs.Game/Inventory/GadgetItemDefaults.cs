using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// The class defaults of the gadget item scripts that a gadget takes where its class default object sets none of them:
/// those of <c>UGadgetItem</c> and <c>UGameplayAbilityItem</c>, and what the script classes derived from them change.
/// </summary>
public static class GadgetItemDefaults
{
    /// <summary><c>UGadgetItem.ActivationCost</c>.</summary>
    public const double ActivationCost = 50;

    /// <summary><c>UGadgetItem.ContinuousCost</c>, a second.</summary>
    public const double ContinuousCost = 10;

    /// <summary><c>UGadgetItem.bUseDynamicActivationCost</c>.</summary>
    public const bool UseDynamicActivationCost = false;

    /// <summary><c>UGadgetItem.bUseActivationDelay</c>.</summary>
    public const bool UseActivationDelay = false;

    /// <summary><c>UGadgetItem.ActivationDelay</c>, in seconds.</summary>
    public const double ActivationDelay = 0.35;

    /// <summary><c>UGadgetItem.bShouldAutomaticallyConsumeActivationCost</c>.</summary>
    public const bool ShouldAutomaticallyConsumeActivationCost = true;

    /// <summary><c>UGameplayAbilityItem.bCancelAbilityOnStopUse</c>.</summary>
    public const bool CancelAbilityOnStopUse = false;

    /// <summary><c>UGameplayAbilityItem.bStopUsingItemWhenAbilityEnds</c>.</summary>
    public const bool StopUsingItemWhenAbilityEnds = true;

    /// <summary>
    /// The defaults of every gadget script class, by its name. A class that changes none is listed too: one that is missing
    /// here has defaults nobody knows, not those of its parent.
    /// </summary>
    public static IReadOnlyDictionary<string, GadgetClassDefaults> ByScriptClass { get; } = new Dictionary<string, GadgetClassDefaults>(StringComparer.Ordinal)
    {
        ["UGadgetItem"] = new(),
        ["UBinocularItem"] = new(),
        ["UCameraItem"] = new(ActivationCost: 0, ContinuousCost: 0),
        ["UGrapplingHookItem"] = new(ContinuousCost: 0),
        [MetalDetectorDefaults.ScriptClass] = new(MetalDetectorDefaults.ActivationCost, MetalDetectorDefaults.PowerPerSecond),
        ["UPoweredDescenderGadgetItem"] = new(ContinuousCost: 12.5, UseActivationDelay: true),
        ["USnaphookItem"] = new(ContinuousCost: 0),
        ["UTetherLauncherGadget"] = new(ActivationCost: 60, ContinuousCost: 0, ShouldAutomaticallyConsumeActivationCost: false),
    };
}

/// <summary>The defaults of one gadget script class: those of <see cref="GadgetItemDefaults"/> unless it changes them.</summary>
/// <param name="ActivationCost">Gadget power that switching it on takes.</param>
/// <param name="ContinuousCost">Gadget power it takes a second while it is on.</param>
/// <param name="UseActivationDelay">Whether the switch-on cost is charged at the end of the activation delay.</param>
/// <param name="ShouldAutomaticallyConsumeActivationCost">Whether starting it charges <paramref name="ActivationCost"/>; otherwise the gadget's own code does.</param>
public sealed record GadgetClassDefaults(
    double ActivationCost = GadgetItemDefaults.ActivationCost,
    double ContinuousCost = GadgetItemDefaults.ContinuousCost,
    bool UseActivationDelay = GadgetItemDefaults.UseActivationDelay,
    bool ShouldAutomaticallyConsumeActivationCost = GadgetItemDefaults.ShouldAutomaticallyConsumeActivationCost);
