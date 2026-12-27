using System.Collections.Immutable;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the gadget items of the catalogue (<see cref="GadgetItemDefinition"/>): every item whose class derives from
/// <c>UGadgetItem</c>, with its <c>ActivationCost</c>, <c>ContinuousCost</c>, <c>GrantedAbility</c>, activation
/// delay/cost flags, and <c>UGameplayAbilityItem</c> stop/cancel flags.
/// </summary>
internal static class GadgetItemReader
{
    private const string GadgetScriptClass = "UGadgetItem";
    private const string ActivationCostMember = "ActivationCost";
    private const string ContinuousCostMember = "ContinuousCost";
    private const string GrantedAbilityMember = "GrantedAbility";
    private const string UseDynamicActivationCostMember = "bUseDynamicActivationCost";
    private const string UseActivationDelayMember = "bUseActivationDelay";
    private const string ActivationDelayMember = "ActivationDelay";
    private const string AutoConsumeActivationCostMember = "bShouldAutomaticallyConsumeActivationCost";
    private const string CancelAbilityOnStopUseMember = "bCancelAbilityOnStopUse";
    private const string StopUsingItemWhenAbilityEndsMember = "bStopUsingItemWhenAbilityEnds";
    private const double DefaultActivationCost = 50;
    private const double DefaultContinuousCost = 10;
    private const double DefaultActivationDelay = 0.35;

    /// <summary>Every gadget item of the catalogue, ordered by technical name (ordinal).</summary>
    /// <exception cref="InvalidDataException">A class default object or its granted ability class cannot be read.</exception>
    public static ImmutableArray<GadgetItemDefinition> Read(ItemSources sources, ItemClasses classes, IEnumerable<ItemAsset> items)
    {
        return [.. items
            .Where(item => sources.Derives(item.Class.ScriptClass, GadgetScriptClass))
            .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(item =>
            {
                PropertyBag values = classes.Defaults(item.Class);
                string script = item.Class.ScriptClass;
                return new GadgetItemDefinition(
                    item.Row.TechnicalName,
                    item.Class.Path,
                    sources.Number(values, script, ActivationCostMember, DefaultActivationCost),
                    sources.Number(values, script, ContinuousCostMember, DefaultContinuousCost),
                    GrantedAbility(sources, item.Class),
                    sources.Flag(values, script, UseDynamicActivationCostMember, false),
                    sources.Flag(values, script, UseActivationDelayMember, false),
                    // The delay gates the drain whatever the flag says; the flag only moves the switch-on cost to its end.
                    sources.Number(values, script, ActivationDelayMember, DefaultActivationDelay),
                    sources.Flag(values, script, AutoConsumeActivationCostMember, true),
                    sources.Flag(values, script, CancelAbilityOnStopUseMember, false),
                    sources.Flag(values, script, StopUsingItemWhenAbilityEndsMember, true));
            })];
    }

    /// <summary>
    /// The class path of the ability a gadget grants (<c>GrantedAbility</c>, set by the most derived class of its chain
    /// that sets it), or <see langword="null"/> when it grants none.
    /// </summary>
    /// <exception cref="InvalidDataException">The class reference cannot be resolved.</exception>
    private static string? GrantedAbility(ItemSources sources, ItemClass type)
    {
        if (sources.Holder(type.DefaultObject, GrantedAbilityMember) is not ({ } own, { } package))
        {
            return null;
        }

        int reference = own.Get<ObjectReference>(GrantedAbilityMember).Value;
        if (reference == 0)
        {
            return null;
        }

        return package.IsImportReference(reference) && package.Header.Imports[-reference - 1] is { Kind: PackageObjectKind.ScriptImport } script
            ? sources.Packages.ScriptPath(script) ?? throw new InvalidDataException($"{type.Path}: the {GrantedAbilityMember} script class is unknown")
            : sources.Packages.Reference(package, reference)?.Path ?? throw new InvalidDataException($"{type.Path}: the {GrantedAbilityMember} class cannot be resolved");
    }
}
