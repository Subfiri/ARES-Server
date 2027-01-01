using System.Collections.Immutable;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the gadget items of the catalogue (<see cref="GadgetItemDefinition"/>): every item whose class derives from
/// <c>UGadgetItem</c>, with its <c>ActivationCost</c>, <c>ContinuousCost</c>, <c>GrantedAbility</c>, activation
/// delay/cost flags, and <c>UGameplayAbilityItem</c> stop/cancel flags, or what its script class sets where its chain
/// stores none (<see cref="GadgetItemDefaults"/>). A Powered Descender comes with its thrust and wear (<see cref="PoweredDescender"/>).
/// </summary>
internal static class GadgetItemReader
{
    private const string GadgetScriptClass = "UGadgetItem";
    private const string DataAssetScript = "UItemDataAsset";
    private const string ActivationCostMember = "ActivationCost";
    private const string ContinuousCostMember = "ContinuousCost";
    private const string GrantedAbilityMember = "GrantedAbility";
    private const string UseDynamicActivationCostMember = "bUseDynamicActivationCost";
    private const string UseActivationDelayMember = "bUseActivationDelay";
    private const string ActivationDelayMember = "ActivationDelay";
    private const string AutoConsumeActivationCostMember = "bShouldAutomaticallyConsumeActivationCost";
    private const string CancelAbilityOnStopUseMember = "bCancelAbilityOnStopUse";
    private const string StopUsingItemWhenAbilityEndsMember = "bStopUsingItemWhenAbilityEnds";

    /// <summary>Every gadget item of the catalogue, ordered by technical name (ordinal).</summary>
    /// <exception cref="InvalidDataException">
    /// A class default object or its granted ability class cannot be read, or the defaults of a gadget's script class are unknown.
    /// </exception>
    public static ImmutableArray<GadgetItemDefinition> Read(ItemSources sources, ItemClasses classes, IEnumerable<ItemAsset> items) =>
    [
        .. items.Where(item => sources.Derives(item.Class.ScriptClass, GadgetScriptClass))
            .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(item =>
            {
                PropertyBag values = classes.Defaults(item.Class);
                return Definition(sources, item.Row.TechnicalName, item.Class.Path, item.Class.ScriptClass, values, GrantedAbility(sources, item.Class)) with
                {
                    Descender = item.Class.ScriptClass == PoweredDescender.ScriptClass ? Descender(sources, values, item.Values) : null,
                };
            }),
    ];

    /// <summary>What a Powered Descender does while it is used.</summary>
    /// <param name="sources">The item sources.</param>
    /// <param name="values">The resolved class default object of its item class.</param>
    /// <param name="asset">The members of its item asset.</param>
    /// <exception cref="InvalidDataException">A member holds a value of the wrong type.</exception>
    public static PoweredDescender Descender(ItemSources sources, PropertyBag values, PropertyBag asset)
    {
        PoweredDescender defaults = PoweredDescender.Default;
        return new PoweredDescender(
            Number("BaseUpwardsVelocity", defaults.UpwardsAcceleration),
            Number("MaxUpwardsVelocity", defaults.MaxUpwardsAcceleration),
            Number("UpwardsVelocityIncrement", defaults.UpwardsAccelerationPerSecond),
            Number("SlowRampVelocityThreshold", defaults.SlowFallVelocity),
            Number("SlowRampMultiplier", defaults.SlowFallShare),
            Number("SidewaysVelocityIncrement", defaults.SidewaysAcceleration),
            sources.Number(asset, DataAssetScript, "DurabilityConsumedPerSecondWhileUsed", defaults.WearPerSecond),
            Number("BulletHitMinPowerDrain", defaults.LeastPowerPerShot),
            Number("BulletHitMaxPowerDrain", defaults.MostPowerPerShot));

        double Number(string member, double fallback) => sources.Number(values, PoweredDescender.ScriptClass, member, fallback);
    }

    /// <summary>
    /// A gadget from the resolved class default object <paramref name="values"/> of its item class and the class path of the
    /// ability it grants.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// A member holds a value of the wrong type, or the defaults of <paramref name="scriptClass"/> are unknown: the install does
    /// not say what a script class sets, so its parent's values could be wrong for it.
    /// </exception>
    public static GadgetItemDefinition Definition(ItemSources sources, string technicalName, string itemClass, string scriptClass, PropertyBag values, string? grantedAbility)
    {
        if (!GadgetItemDefaults.ByScriptClass.TryGetValue(scriptClass, out GadgetClassDefaults? defaults))
        {
            throw new InvalidDataException($"{itemClass}: the defaults of gadget script class {scriptClass} are not known");
        }

        return new GadgetItemDefinition(
            technicalName,
            itemClass,
            sources.Number(values, scriptClass, ActivationCostMember, defaults.ActivationCost),
            sources.Number(values, scriptClass, ContinuousCostMember, defaults.ContinuousCost),
            grantedAbility,
            sources.Flag(values, scriptClass, UseDynamicActivationCostMember, GadgetItemDefaults.UseDynamicActivationCost),
            sources.Flag(values, scriptClass, UseActivationDelayMember, defaults.UseActivationDelay),
            // The delay gates the drain whatever the flag says; the flag only moves the switch-on cost to its end.
            sources.Number(values, scriptClass, ActivationDelayMember, GadgetItemDefaults.ActivationDelay),
            sources.Flag(values, scriptClass, AutoConsumeActivationCostMember, defaults.ShouldAutomaticallyConsumeActivationCost),
            sources.Flag(values, scriptClass, CancelAbilityOnStopUseMember, GadgetItemDefaults.CancelAbilityOnStopUse),
            sources.Flag(values, scriptClass, StopUsingItemWhenAbilityEndsMember, GadgetItemDefaults.StopUsingItemWhenAbilityEnds));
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
