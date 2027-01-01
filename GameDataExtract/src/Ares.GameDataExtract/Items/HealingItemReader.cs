using System.Collections.Immutable;
using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the healing items of the catalogue (<see cref="HealingItemDefinition"/>): every item whose class derives from
/// <c>UHealingDualUseItem</c>, <c>UShieldRepairItem</c> or <c>UDefibItem</c>, or from <c>UDualUseItem</c> and affects the
/// health or the stamina, which its effects tell for the stamina when it names no attribute, with the use values of its class default object (or <see cref="HealingItemDefaults"/> where its chain sets none)
/// and the use flags of its data asset. Food, whose effect tells what it gives, is left out when that effect
/// derives from a class that is not read (<see cref="GameplayEffectReader.Knows"/>).
/// </summary>
internal static class HealingItemReader
{
    private const string DualUseScriptClass = "UDualUseItem";
    private const string AffectedAttributeMember = "PrimaryAffectedAttribute";
    private const string HealingScriptClass = "UHealingDualUseItem";
    private const string ShieldRepairScriptClass = "UShieldRepairItem";
    private const string IntegratedShieldRepairScriptClass = "UIntegratedShieldRepairItem";
    private const string DefibScriptClass = "UDefibItem";
    private const string IntegratedDefibScriptClass = "UIntegratedDefibItem";
    private const string DataAssetScriptClass = "UItemDataAsset";
    private const string ArmorOverTimeScriptStruct = "FArmorOverTimeConfig";
    private const string EffectMember = "Effect";
    private const string FinishUseEffectMember = "FinishUseEffect";
    private const string FinishUseEffectSourceMember = "FinishUseEffectSource";

    /// <summary>Every healing item of the catalogue, ordered by technical name (ordinal).</summary>
    /// <exception cref="InvalidDataException">A class default object or its effect class cannot be read.</exception>
    public static ImmutableArray<HealingItemDefinition> Read(ItemSources sources, ItemClasses classes, IEnumerable<ItemAsset> items)
    {
        GameplayEffectReader effects = new(sources);
        DamageEffectReader damage = new(sources);
        return [.. items
            .Select(item => (Item: item, Kind: KindOf(sources, item.Class.ScriptClass, () => classes.Defaults(item.Class)) ?? KindByEffect(sources, effects, item.Class, classes.Defaults)))
            .Where(entry => entry.Kind is not null && (!ByItsEffect(sources, entry.Item.Class, entry.Kind) || effects.Knows(Effect(sources, entry.Item.Class))))
            .OrderBy(entry => entry.Item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(entry => (entry.Item, Read: Definition(sources, entry.Item.Row.TechnicalName, entry.Item.Class.Path, entry.Item.Class.ScriptClass,
                classes.Defaults(entry.Item.Class), entry.Item.Values, EffectClass(sources, entry.Item.Class, entry.Kind!.Value),
                FinishUseEffect(sources, entry.Item.Class),
                entry.Kind == HealingEffectKind.Stamina ? StaminaEffects(sources, effects, entry.Item.Class) : null,
                entry.Kind == HealingEffectKind.Health && ByItsEffect(sources, entry.Item.Class, entry.Kind) ? HealthGiven(sources, effects, damage, entry.Item.Class) : null)))
            .Select(entry => entry.Read.Kind == HealingEffectKind.Stamina ? OnHealth(sources, effects, damage, entry.Item.Class, entry.Read) : entry.Read)];
    }

    // Whether only the effect of an item tells what it gives: food for the health or the stamina, unlike what heals by its class.
    private static bool ByItsEffect(ItemSources sources, ItemClass type, HealingEffectKind? kind) =>
        kind == HealingEffectKind.Stamina || (kind == HealingEffectKind.Health && !sources.Derives(type.ScriptClass, HealingScriptClass));

    // An item that names no attribute it affects still restores stamina when one of its effects gives some.
    private static HealingEffectKind? KindByEffect(ItemSources sources, GameplayEffectReader effects, ItemClass type, Func<ItemClass, PropertyBag> values) =>
        sources.Derives(type.ScriptClass, DualUseScriptClass)
        && string.IsNullOrEmpty(sources.Struct(values(type), type.ScriptClass, AffectedAttributeMember)?.Get("AttributeName", string.Empty))
        && effects.Knows(Effect(sources, type))
        && StaminaEffects(sources, effects, type).Any(effect => effect.Modifiers.Any(GivesStamina)) ? HealingEffectKind.Stamina : null;

    // What the effects of an item that restores stamina do to the health.
    private static HealingItemDefinition OnHealth(ItemSources sources, GameplayEffectReader effects, DamageEffectReader damage, ItemClass type, HealingItemDefinition item)
    {
        ExportRef effect = Effect(sources, type);
        (double Damage, double Health)[] changes = [damage.OnHealth(effect), .. effects.Applies(effect).Select(damage.OnHealth)];
        return item with { Damage = changes.Sum(change => change.Damage), Health = changes.Sum(change => change.Health) };
    }

    /// <summary>
    /// What an item of script class <paramref name="scriptClass"/> restores, or <see langword="null"/> for an item that heals
    /// nothing. The class default object's <paramref name="values"/> are only asked for when the script class alone does not tell.
    /// </summary>
    public static HealingEffectKind? KindOf(ItemSources sources, string scriptClass, Func<PropertyBag> values)
    {
        return sources.Derives(scriptClass, HealingScriptClass) ? HealingEffectKind.Health
            : sources.Derives(scriptClass, ShieldRepairScriptClass) ? HealingEffectKind.Shield
            : sources.Derives(scriptClass, DefibScriptClass) ? HealingEffectKind.Revive
            : sources.Derives(scriptClass, DualUseScriptClass) ? Affected()
            : null;

        HealingEffectKind? Affected() => sources.Struct(values(), scriptClass, AffectedAttributeMember)?.Get("AttributeName", string.Empty) switch
        {
            PropertyNames.Stamina => HealingEffectKind.Stamina,
            PropertyNames.Health => HealingEffectKind.Health,
            _ => null,
        };
    }

    // What an effect that heals at once gives: the healing of an item whose class has no amount of its own.
    private static double HealthGiven(ItemSources sources, GameplayEffectReader effects, DamageEffectReader damage, ItemClass type)
    {
        ExportRef effect = Effect(sources, type);
        (double dealt, double given) = damage.OnHealth(effect);
        return effects.Read(effect) is { DurationPolicy: GameplayEffectDurationPolicy.Instant, Modifiers.Count: 0 } && dealt == 0 && given > 0 && !effects.Applies(effect).Any()
            ? given
            : throw new InvalidDataException($"{type.Path}: its effect does not give health in a way that is read");
    }

    /// <summary>
    /// The healing item of data asset <paramref name="technicalName"/>, from the resolved class default object
    /// <paramref name="values"/> of its item class, the properties <paramref name="asset"/> of its data asset, the class
    /// path of the gameplay effect it applies, the object path of the effect it plays when a use completes and, for an
    /// item that restores stamina, the gameplay effects a use applies, or for food that heals, the health its effect gives.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The script class heals nothing, a member holds a value of the wrong type, or no effect of a stamina item gives stamina.
    /// </exception>
    public static HealingItemDefinition Definition(ItemSources sources, string technicalName, string itemClass, string scriptClass,
        PropertyBag values, PropertyBag asset, string? effectClass, string? finishUseEffect, IReadOnlyList<GameplayEffectDefinition>? staminaEffects = null,
        double? healthGiven = null)
    {
        HealingEffectKind kind = KindOf(sources, scriptClass, () => values)
            ?? (staminaEffects is not null ? HealingEffectKind.Stamina : throw new InvalidDataException($"{itemClass}: {scriptClass} is not a healing item class"));
        bool integrated = sources.Derives(scriptClass, IntegratedShieldRepairScriptClass) || sources.Derives(scriptClass, IntegratedDefibScriptClass);
        bool infiniteUses = sources.Flag(values, scriptClass, "bInfiniteUses", integrated);
        bool consumedOnUse = sources.Flag(asset, DataAssetScriptClass, "bConsumedOnUse", HealingItemDefaults.ConsumedOnUse);
        bool enablesPrediction = sources.Flag(asset, DataAssetScriptClass, "bEnablesPrediction", HealingItemDefaults.EnablesPrediction);
        bool blockSprint = sources.Flag(values, scriptClass, "bBlockSprintDuringPrimaryUse", HealingItemDefaults.BlockSprintDuringPrimaryUse);
        double useDistance = sources.Number(values, scriptClass, "UseDistance", HealingItemDefaults.UseDistance);
        ItemUseEffectPositionSource finishUseEffectSource = FinishUseEffectSource(sources, values, scriptClass);
        return kind switch
        {
            HealingEffectKind.Health when healthGiven is { } given => new HealingItemDefinition(technicalName, itemClass, kind,
                given,
                false,
                0,
                null,
                sources.Number(values, scriptClass, "HoldDuration", HealingItemDefaults.HoldDuration),
                useDistance,
                0,
                infiniteUses,
                consumedOnUse,
                sources.Flag(values, scriptClass, "bStopWhenAtMax", HealingItemDefaults.StopWhenAtMax),
                false,
                enablesPrediction,
                sources.Flag(values, scriptClass, "bWalkOnPrimaryUse", HealingItemDefaults.WalkOnPrimaryUse),
                blockSprint,
                effectClass,
                finishUseEffect,
                finishUseEffectSource),
            HealingEffectKind.Health => new HealingItemDefinition(technicalName, itemClass, kind,
                sources.Number(values, scriptClass, "Healing", HealingItemDefaults.Healing),
                sources.Flag(values, scriptClass, "bOverTime", HealingItemDefaults.OverTime),
                sources.Number(values, scriptClass, "Duration", HealingItemDefaults.Duration),
                null,
                sources.Number(values, scriptClass, "HoldDuration", HealingItemDefaults.HoldDuration),
                useDistance,
                0,
                infiniteUses,
                consumedOnUse,
                sources.Flag(values, scriptClass, "bStopWhenAtMax", HealingItemDefaults.StopWhenAtMax),
                sources.Flag(values, scriptClass, "bBlockUseWhenBeingHealedOverTime", HealingItemDefaults.BlockUseWhenBeingHealedOverTime),
                enablesPrediction,
                sources.Flag(values, scriptClass, "bWalkOnPrimaryUse", HealingItemDefaults.WalkOnPrimaryUse),
                blockSprint,
                effectClass,
                finishUseEffect,
                finishUseEffectSource),
            HealingEffectKind.Shield => new HealingItemDefinition(technicalName, itemClass, kind,
                sources.Number(values, scriptClass, "ArmorToRepair", HealingItemDefaults.ArmorToRepair),
                sources.Flag(values, scriptClass, "bRepairOverTime", HealingItemDefaults.RepairOverTime),
                0,
                RepairOverTime(sources, values, scriptClass),
                sources.Number(values, scriptClass, "HoldDuration", HealingItemDefaults.ShieldRepairHoldDuration),
                useDistance,
                integrated ? sources.Number(values, scriptClass, "Cooldown", HealingItemDefaults.IntegratedShieldRepairCooldown) : 0,
                infiniteUses,
                consumedOnUse,
                sources.Flag(values, scriptClass, "bStopWhenAtMax", HealingItemDefaults.StopWhenAtMax),
                false,
                enablesPrediction,
                sources.Flag(values, scriptClass, "bWalkOnPrimaryUse", HealingItemDefaults.ShieldRepairWalkOnPrimaryUse),
                blockSprint,
                effectClass,
                finishUseEffect,
                finishUseEffectSource),
            HealingEffectKind.Revive => new HealingItemDefinition(technicalName, itemClass, kind,
                sources.Number(values, scriptClass, "ReviveWithHealth", HealingItemDefaults.ReviveWithHealth),
                false,
                0,
                null,
                sources.Number(values, scriptClass, "HoldDuration", HealingItemDefaults.DefibHoldDuration),
                useDistance,
                integrated ? sources.Number(values, scriptClass, "Cooldown", HealingItemDefaults.IntegratedDefibCooldown) : 0,
                infiniteUses,
                consumedOnUse,
                false,
                false,
                enablesPrediction,
                sources.Flag(values, scriptClass, "bWalkOnPrimaryUse", HealingItemDefaults.WalkOnPrimaryUse),
                blockSprint,
                effectClass,
                finishUseEffect,
                finishUseEffectSource),
            HealingEffectKind.Stamina => new HealingItemDefinition(technicalName, itemClass, kind,
                GivenStamina(itemClass, staminaEffects).Where(effect => effect.DurationPolicy == GameplayEffectDurationPolicy.Instant)
                    .Sum(effect => effect.Modifiers.Where(GivesStamina).Sum(modifier => modifier.Coefficient)),
                GivenStamina(itemClass, staminaEffects).Any(effect => effect.Duration is not null),
                GivenStamina(itemClass, staminaEffects).Max(effect => effect.Duration ?? 0),
                null,
                sources.Number(values, scriptClass, "HoldDuration", HealingItemDefaults.HoldDuration),
                useDistance,
                0,
                infiniteUses,
                consumedOnUse,
                sources.Flag(values, scriptClass, "bStopWhenAtMax", HealingItemDefaults.StopWhenAtMax),
                false,
                enablesPrediction,
                sources.Flag(values, scriptClass, "bWalkOnPrimaryUse", HealingItemDefaults.WalkOnPrimaryUse),
                blockSprint,
                effectClass,
                finishUseEffect,
                finishUseEffectSource)
            {
                StaminaEffects = staminaEffects,
                BlockUseWhileStaminaRechargeBlocked = sources.Flag(values, scriptClass, "bBlockUseWhileStaminaRegenBlockedByForrestRun",
                    HealingItemDefaults.BlockUseWhileStaminaRechargeBlocked),
            },
            _ => throw new InvalidDataException($"{itemClass}: unknown healing kind {kind}"),
        };
    }

    /// <summary>
    /// The effects among <paramref name="effects"/> that give stamina: at once, or every period while they last. An effect that
    /// does anything else to it, or for good, is refused rather than misread.
    /// </summary>
    /// <exception cref="InvalidDataException">None gives stamina, or one changes it in another way.</exception>
    private static GameplayEffectDefinition[] GivenStamina(string itemClass, IReadOnlyList<GameplayEffectDefinition>? effects)
    {
        GameplayEffectDefinition[] given = [.. (effects ?? []).Where(effect => effect.Modifiers.Any(modifier => modifier.Attribute == PropertyNames.Stamina))];
        bool known = given.Length > 0 && given.All(effect => effect.Modifiers.All(modifier => modifier.Attribute != PropertyNames.Stamina || GivesStamina(modifier))
            && (effect.DurationPolicy == GameplayEffectDurationPolicy.Instant || effect is { Duration: > 0, IsPeriodic: true }));
        return known ? given : throw new InvalidDataException($"{itemClass}: its effects do not give stamina in a way that is read");
    }

    private static bool GivesStamina(GameplayEffectModifier modifier) => modifier is
    {
        Attribute: PropertyNames.Stamina,
        Operation: GameplayModifierOperation.AddBase,
        MagnitudeKind: GameplayMagnitudeKind.ScalableFloat,
        Coefficient: > 0,
    };

    /// <summary>The gameplay effects a use of an item applies: its <c>Effect</c> and those that effect applies along with itself.</summary>
    /// <exception cref="InvalidDataException">The item names no effect, or one cannot be read.</exception>
    private static GameplayEffectDefinition[] StaminaEffects(ItemSources sources, GameplayEffectReader effects, ItemClass type)
    {
        ExportRef effect = Effect(sources, type);
        return [effects.Read(effect), .. effects.Applies(effect).Select(effects.Read)];
    }

    /// <summary>The Blueprint class of the gameplay effect a use of an item applies (<c>Effect</c>).</summary>
    /// <exception cref="InvalidDataException">The item names none, or it cannot be resolved.</exception>
    private static ExportRef Effect(ItemSources sources, ItemClass type) =>
        sources.Holder(type.DefaultObject, EffectMember) is ({ } own, { } package)
        && sources.Packages.Reference(package, own.Get<ObjectReference>(EffectMember).Value) is { } found
            ? found
            : throw new InvalidDataException($"{type.Path}: the {EffectMember} class cannot be resolved");

    /// <summary>The <c>RepairOverTimeConfig</c> of a shield repair item, its members defaulting to the struct's.</summary>
    private static ArmorOverTimeConfig RepairOverTime(ItemSources sources, PropertyBag values, string scriptClass)
    {
        PropertyBag? config = sources.Struct(values, scriptClass, "RepairOverTimeConfig");
        return new ArmorOverTimeConfig(
            Member("ArmorPerSecond", HealingItemDefaults.ArmorPerSecond),
            Member("ReceivePeriod", HealingItemDefaults.ReceivePeriod),
            Member("InitialExtraDelay", HealingItemDefaults.InitialExtraDelay));

        double Member(string member, double fallback) =>
            config is null ? fallback : sources.Number(config, ArmorOverTimeScriptStruct, member, fallback);
    }

    /// <summary>Where an item's completion effect plays (<c>FinishUseEffectSource</c>), the script class default when unset.</summary>
    /// <exception cref="InvalidDataException">The member holds no known position, or the script class chain has no such member.</exception>
    private static ItemUseEffectPositionSource FinishUseEffectSource(ItemSources sources, PropertyBag values, string scriptClass)
    {
        ItemUseEffectPositionSource source = (ItemUseEffectPositionSource)sources.Byte(values, scriptClass, FinishUseEffectSourceMember,
            (byte)HealingItemDefaults.FinishUseEffectSource);
        return Enum.IsDefined(source) ? source : throw new InvalidDataException($"{scriptClass}.{FinishUseEffectSourceMember} holds unknown position {source}");
    }

    /// <summary>
    /// The object path of the effect data asset an item plays when a use completes (<c>FinishUseEffect</c>, set by the
    /// most derived object of its chain that sets it), or <see langword="null"/> when it plays none.
    /// </summary>
    /// <exception cref="InvalidDataException">The object reference cannot be resolved.</exception>
    private static string? FinishUseEffect(ItemSources sources, ItemClass type)
    {
        if (sources.Holder(type.DefaultObject, FinishUseEffectMember) is not ({ } own, { } package))
        {
            return null;
        }

        int reference = own.Get<ObjectReference>(FinishUseEffectMember).Value;
        return reference == 0
            ? null
            : sources.Packages.Reference(package, reference)?.Path ?? throw new InvalidDataException($"{type.Path}: the {FinishUseEffectMember} asset cannot be resolved");
    }

    /// <summary>
    /// The class path of the gameplay effect an item applies (<c>Effect</c>, set by the most derived class of its chain
    /// that sets it, else the script class default), or <see langword="null"/> when it applies none.
    /// </summary>
    /// <exception cref="InvalidDataException">The class reference cannot be resolved.</exception>
    private static string? EffectClass(ItemSources sources, ItemClass type, HealingEffectKind kind)
    {
        if (kind == HealingEffectKind.Revive)
        {
            return null;
        }

        if (sources.Holder(type.DefaultObject, EffectMember) is not ({ } own, { } package))
        {
            return kind == HealingEffectKind.Health ? HealingItemDefaults.HealingEffectClass : null;
        }

        int reference = own.Get<ObjectReference>(EffectMember).Value;
        if (reference == 0)
        {
            return null;
        }

        return package.IsImportReference(reference) && package.Header.Imports[-reference - 1] is { Kind: PackageObjectKind.ScriptImport } script
            ? sources.Packages.ScriptPath(script) ?? throw new InvalidDataException($"{type.Path}: the {EffectMember} script class is unknown")
            : sources.Packages.Reference(package, reference)?.Path ?? throw new InvalidDataException($"{type.Path}: the {EffectMember} class cannot be resolved");
    }
}
