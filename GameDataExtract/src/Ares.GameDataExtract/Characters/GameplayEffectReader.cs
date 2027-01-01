using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Scripts;

namespace Ares.GameDataExtract.Characters;

/// <summary>
/// Reads a gameplay effect Blueprint class (<see cref="GameplayEffectDefinition"/>) that derives from the native
/// <c>UGameplayEffect</c> or a script effect class (<see cref="GameplayEffectBaseClass.ByPath"/>), itself or through other
/// Blueprint effects without components, whose values it has unless it stores its own: duration, period and
/// modifiers from its class default object (each read as far as <see cref="GameplayEffectSchemas.GameplayEffect"/> knows
/// the class), its tags from its asset tags, target tags, target tag requirements (the ongoing ones) and remove-other
/// effect components. Other components are not read. Values the class default does not store take the base class's.
/// Magnitudes scaled by a curve, tag requirement queries and removal queries other than "any of these owned tags" are
/// refused rather than misread.
/// </summary>
internal sealed class GameplayEffectReader
{
    /// <summary><c>UGameplayEffect.bExecutePeriodicEffectOnApplication</c>.</summary>
    private const bool DefaultExecutePeriodicOnApplication = true;

    /// <summary><c>FAttributeBasedFloat.Coefficient</c>.</summary>
    private const double DefaultCoefficient = 1;

    private const int MaxDepth = 32;

    // FGameplayTagQuery token stream: version, whether a root expression follows, then the expression.
    private const int AnyTagsMatchExpression = 1;
    private const int TokenStreamHeader = 2;

    private static readonly string[] s_members = ["DurationPolicy", "DurationMagnitude", "Period", "bExecutePeriodicEffectOnApplication", "Modifiers"];

    private readonly ItemSources _sources;
    private readonly ClassSchemas _classes;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public GameplayEffectReader(ItemSources sources)
    {
        _sources = sources;
        ScriptTypeSchemas scripts = sources.Layouts.Schemas(GameplayEffectSchemas.ScriptBases);
        _classes = new ClassSchemas(sources.Packages, path => GameplayEffectSchemas.ByPath.GetValueOrDefault(path) ?? scripts.ForPath(path));
    }

    /// <summary>The script path of the first class that is no Blueprint among those <paramref name="effectClass"/> (a Blueprint class export) derives from.</summary>
    /// <exception cref="InvalidDataException">That is no class of <see cref="GameplayEffectBaseClass.ByPath"/>, or a Blueprint effect between them has components.</exception>
    public string BaseClass(ExportRef effectClass) =>
        KnownBase(effectClass) ?? throw new InvalidDataException($"{effectClass.Path} does not derive from a known gameplay effect class in a way that is read");

    /// <summary>Whether <see cref="Read"/> knows the classes <paramref name="effectClass"/> derives from.</summary>
    public bool Knows(ExportRef effectClass) => KnownBase(effectClass) is not null;

    // How an effect's own components stand to those of the Blueprint effect it derives from is not known.
    private string? KnownBase(ExportRef effectClass)
    {
        IReadOnlyList<ExportRef> chain = Chain(effectClass);
        PackageObjectIndex super = chain[^1].Export.Super;
        string? path = super.Kind == PackageObjectKind.ScriptImport ? _sources.Packages.ScriptPath(super) : null;
        return path is not null && GameplayEffectBaseClass.ByPath.ContainsKey(path)
            && !chain.Skip(1).Any(parent => Components(ArcBlueprints.ClassDefault(parent)).Any()) ? path : null;
    }

    /// <summary><paramref name="effectClass"/>, then each Blueprint class it derives from.</summary>
    /// <exception cref="InvalidDataException">A class cannot be resolved, or there are too many.</exception>
    private List<ExportRef> Chain(ExportRef effectClass)
    {
        List<ExportRef> chain = [effectClass];
        while (chain[^1].Export.Super.Kind is PackageObjectKind.PackageImport or PackageObjectKind.Export)
        {
            if (chain.Count >= MaxDepth)
            {
                throw new InvalidDataException($"{effectClass.Path}: the class chain is too long");
            }

            chain.Add(_sources.Packages.Resolve(chain[^1].Package, chain[^1].Export.Super)
                ?? throw new InvalidDataException($"{chain[^1].Path}: the super class cannot be resolved"));
        }

        return chain;
    }

    /// <summary>
    /// The members <paramref name="names"/> the class default object of <paramref name="effectClass"/> stores, over those of
    /// the Blueprint classes it derives from.
    /// </summary>
    /// <param name="effectClass">The effect.</param>
    /// <param name="names">The members.</param>
    /// <param name="classes">The effect classes as far as the members need them; those this reader knows when omitted.</param>
    /// <exception cref="InvalidDataException">The class has no such member, or one cannot be read.</exception>
    public PropertyBag Stored(ExportRef effectClass, IReadOnlyList<string> names, ClassSchemas? classes = null) =>
        Chain(effectClass).Select(type => Own(type, names, classes ?? _classes)).Aggregate((derived, parent) => derived.Over(parent));

    private static PropertyBag Own(ExportRef effectClass, IReadOnlyList<string> names, ClassSchemas classes)
    {
        ExportRef defaults = ArcBlueprints.ClassDefault(effectClass);
        return SchemaPrefix.Read(defaults.Package, defaults.Export, classes.ForObject(defaults), names);
    }

    /// <summary>The effect class <paramref name="effectClass"/> (a Blueprint class export).</summary>
    /// <exception cref="InvalidDataException">The class derives from no known effect class (see <see cref="Knows"/>), or a value cannot be read.</exception>
    public GameplayEffectDefinition Read(ExportRef effectClass)
    {
        GameplayEffectBaseClass baseClass = GameplayEffectBaseClass.ByPath[BaseClass(effectClass)];
        PropertyBag values = Stored(effectClass, s_members);
        GameplayEffectDurationPolicy policy = (GameplayEffectDurationPolicy)values.Get("DurationPolicy", (byte)baseClass.DurationPolicy);
        if (!Enum.IsDefined(policy))
        {
            throw new InvalidDataException($"{effectClass.Path}: unknown duration policy {policy}");
        }

        double? duration = policy == GameplayEffectDurationPolicy.HasDuration ? Duration(effectClass, values) : null;
        GameplayEffectModifier[] modifiers = [.. values.Get<object[]>("Modifiers", []).Select(entry => Modifier(effectClass, (PropertyBag)entry))];
        List<string> assetTags = [.. baseClass.AssetTags];
        List<string> grantedTags = [];
        List<string> required = [];
        List<string> ignored = [];
        List<string> removes = [];
        foreach (ExportRef component in Components(ArcBlueprints.ClassDefault(effectClass)))
        {
            string? type = _sources.Packages.ScriptPath(component.Export.Class);
            StructSchema? schema = type is null ? null : GameplayEffectSchemas.ByPath.GetValueOrDefault(type);
            if (schema is null || type == GameplayEffectSchemas.GameplayEffectClass)
            {
                continue;
            }

            PropertyBag own = PropertyReader.ReadExport(component.Package, component.Export, schema, ItemSources.ExportTrailer);
            switch (type)
            {
                case GameplayEffectSchemas.AssetTagsComponentClass:
                    assetTags.AddRange(CombinedTags(own, "InheritableAssetTags").Except(assetTags, StringComparer.Ordinal));
                    break;
                case GameplayEffectSchemas.TargetTagsComponentClass:
                    grantedTags.AddRange(CombinedTags(own, "InheritableGrantedTagsContainer"));
                    break;
                case GameplayEffectSchemas.TargetTagRequirementsComponentClass:
                    PropertyBag ongoing = own.Get("OngoingTagRequirements", Empty(GameplayEffectSchemas.TagRequirements));
                    required.AddRange(ongoing.Get<string[]>("RequireTags", []));
                    ignored.AddRange(ongoing.Get<string[]>("IgnoreTags", []));
                    if (QueryTags(ongoing.Get("TagQuery", Empty(EngineStructs.GameplayTagQuery))) is not null)
                    {
                        throw new InvalidDataException($"{component.Path}: ongoing tag requirement queries are not read");
                    }

                    break;
                case GameplayEffectSchemas.RemoveOtherComponentClass:
                    removes.AddRange(RemovedTags(component, own));
                    break;
            }
        }

        GameplayPeriodInhibitionPolicy inhibition = (GameplayPeriodInhibitionPolicy)values.Get("PeriodicInhibitionPolicy", (byte)GameplayPeriodInhibitionPolicy.NeverReset);
        if (!Enum.IsDefined(inhibition))
        {
            throw new InvalidDataException($"{effectClass.Path}: unknown period inhibition policy {inhibition}");
        }

        return new GameplayEffectDefinition(effectClass.Path, policy, duration, ScalableValue(effectClass, values, "Period", 0),
            values.Get("bExecutePeriodicEffectOnApplication", DefaultExecutePeriodicOnApplication), inhibition, modifiers, assetTags, grantedTags, required, ignored,
            removes);
    }

    /// <summary>The effect classes that <paramref name="effectClass"/> (a Blueprint class export) applies to its target along with itself.</summary>
    /// <exception cref="InvalidDataException">One of them cannot be resolved.</exception>
    public IReadOnlyList<ExportRef> Applies(ExportRef effectClass) =>
    [
        .. from component in Components(ArcBlueprints.ClassDefault(effectClass))
           where _sources.Packages.ScriptPath(component.Export.Class) == GameplayEffectSchemas.AdditionalEffectsComponentClass
           from applied in PropertyReader.ReadPrefix(component.Package, CookedPackage.StartOf(component.Export), GameplayEffectSchemas.AdditionalEffectsComponent, out _)
               .Get<object[]>("OnApplicationGameplayEffects", [])
           select _sources.Packages.Reference(component.Package, ((PropertyBag)applied).Get<ObjectReference>("EffectClass").Value)
               ?? throw new InvalidDataException($"{component.Path} applies an effect that cannot be resolved"),
    ];

    /// <summary>The components of the class default object <paramref name="defaults"/> in its own package, in export order.</summary>
    private static IEnumerable<ExportRef> Components(ExportRef defaults)
    {
        string prefix = defaults.Path + ":";
        return defaults.Package.Exports
            .Select(export => new ExportRef(defaults.Package, export))
            .Where(export => export.Path.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static double Duration(ExportRef effectClass, PropertyBag values)
    {
        PropertyBag magnitude = values.Get("DurationMagnitude", Empty(GameplayEffectSchemas.ModifierMagnitude));
        return magnitude.Get("MagnitudeCalculationType", (byte)GameplayMagnitudeKind.ScalableFloat) == (byte)GameplayMagnitudeKind.ScalableFloat
            ? ScalableValue(effectClass, magnitude, "ScalableFloatMagnitude", 0)
            : throw new InvalidDataException($"{effectClass.Path}: only fixed durations are read");
    }

    private static GameplayEffectModifier Modifier(ExportRef effectClass, PropertyBag modifier)
    {
        PropertyBag attribute = modifier.Get("Attribute", Empty(ItemAssetSchemas.GameplayAttribute));
        GameplayModifierOperation operation = (GameplayModifierOperation)modifier.Get("ModifierOp", (byte)GameplayModifierOperation.AddBase);
        PropertyBag magnitude = modifier.Get("ModifierMagnitude", Empty(GameplayEffectSchemas.ModifierMagnitude));
        GameplayMagnitudeKind kind = (GameplayMagnitudeKind)magnitude.Get("MagnitudeCalculationType", (byte)GameplayMagnitudeKind.ScalableFloat);
        if (!Enum.IsDefined(operation) || !Enum.IsDefined(kind))
        {
            throw new InvalidDataException($"{effectClass.Path}: unknown modifier operation {operation} or magnitude {kind}");
        }

        string name = attribute.Get("AttributeName", string.Empty);
        switch (kind)
        {
            case GameplayMagnitudeKind.ScalableFloat:
                return new GameplayEffectModifier(name, operation, kind, ScalableValue(effectClass, magnitude, "ScalableFloatMagnitude", 0), 0, 0, null,
                    GameplayAttributeSource.Source, false);
            case GameplayMagnitudeKind.AttributeBased:
                PropertyBag based = magnitude.Get("AttributeBasedMagnitude", Empty(GameplayEffectSchemas.AttributeBasedFloat));
                PropertyBag backing = based.Get("BackingAttribute", Empty(GameplayEffectSchemas.AttributeCaptureDefinition));
                if (based.Get("AttributeCalculationType", (byte)0) != 0 || Curve(based.Get("AttributeCurve", Empty(GameplayEffectSchemas.CurveTableRowHandle))))
                {
                    throw new InvalidDataException($"{effectClass.Path}: only attribute magnitudes of the plain attribute value are read");
                }

                GameplayAttributeSource source = (GameplayAttributeSource)backing.Get("AttributeSource", (byte)GameplayAttributeSource.Source);
                return new GameplayEffectModifier(name, operation, kind,
                    ScalableValue(effectClass, based, "Coefficient", DefaultCoefficient),
                    ScalableValue(effectClass, based, "PreMultiplyAdditiveValue", 0),
                    ScalableValue(effectClass, based, "PostMultiplyAdditiveValue", 0),
                    CapturedAttribute(effectClass, backing.Get("AttributeToCapture", Empty(ItemAssetSchemas.GameplayAttribute))),
                    Enum.IsDefined(source) ? source : throw new InvalidDataException($"{effectClass.Path}: unknown attribute source {source}"),
                    backing.Get("bSnapshot", false));
            default:
                return new GameplayEffectModifier(name, operation, kind, 0, 0, 0, null, GameplayAttributeSource.Source, false);
        }
    }

    private static string CapturedAttribute(ExportRef effectClass, PropertyBag attribute) =>
        attribute.Get("AttributeName", string.Empty) is { Length: > 0 } name ? name : throw new InvalidDataException($"{effectClass.Path}: a magnitude captures no attribute");

    /// <summary>
    /// The value of the scalable float <paramref name="member"/> of <paramref name="holder"/>, <paramref name="fallback"/>
    /// (the holder's default) when the holder does not store it.
    /// </summary>
    /// <exception cref="InvalidDataException">The value is scaled by a curve.</exception>
    private static double ScalableValue(ExportRef effectClass, PropertyBag holder, string member, double fallback)
    {
        if (!holder.Contains(member))
        {
            return holder.IsZero ? 0 : fallback;
        }

        PropertyBag scalable = holder.Get<PropertyBag>(member);
        if (Curve(scalable.Get("Curve", Empty(GameplayEffectSchemas.CurveTableRowHandle))))
        {
            throw new InvalidDataException($"{effectClass.Path}: {member} is scaled by a curve, which is not read");
        }

        return scalable.IsZero ? 0 : scalable.Get<object?>("Value", null) switch
        {
            null => fallback,
            float value => value,
            double value => value,
            { } other => throw new InvalidDataException($"{effectClass.Path}: {member} holds a {other.GetType().Name}"),
        };
    }

    private static bool Curve(PropertyBag handle) => handle.Get("CurveTable", new ObjectReference(0)).Value != 0;

    private static string[] CombinedTags(PropertyBag component, string member) =>
        component.Get(member, Empty(GameplayEffectSchemas.InheritedTagContainer)).Get<string[]>("CombinedTags", []);

    /// <summary>The tags of the removal queries of a remove-other component; empty queries match nothing.</summary>
    /// <exception cref="InvalidDataException">A query is not a single "any of these owned tags" query.</exception>
    private static IEnumerable<string> RemovedTags(ExportRef component, PropertyBag own)
    {
        foreach (PropertyBag query in own.Get<object[]>("RemoveGameplayEffectQueries", []).Cast<PropertyBag>())
        {
            string[] others = ["EffectTagQuery", "SourceTagQuery", "SourceAggregateTagQuery"];
            if (others.Any(member => QueryTags(query.Get(member, Empty(EngineStructs.GameplayTagQuery))) is not null)
                || query.Get("ModifyingAttribute", Empty(ItemAssetSchemas.GameplayAttribute)).Get("AttributeName", string.Empty).Length > 0
                || query.Get("EffectSource", new ObjectReference(0)).Value != 0
                || query.Get("EffectDefinition", new ObjectReference(0)).Value != 0)
            {
                throw new InvalidDataException($"{component.Path}: only removal queries on the effects' owned tags are read");
            }

            foreach (string tag in QueryTags(query.Get("OwningTagQuery", Empty(EngineStructs.GameplayTagQuery))) ?? [])
            {
                yield return tag;
            }
        }
    }

    /// <summary>
    /// The tags of a tag query that matches any of them, or <see langword="null"/> for an empty query.
    /// </summary>
    /// <exception cref="InvalidDataException">The query is another kind of expression.</exception>
    private static string[]? QueryTags(PropertyBag query)
    {
        byte[] stream = [.. query.Get<object[]>("QueryTokenStream", []).Cast<byte>()];
        string[] dictionary = [.. query.Get<object[]>("TagDictionary", []).Cast<PropertyBag>().Select(tag => tag.Get("TagName", string.Empty))];
        if (stream.Length <= TokenStreamHeader || stream[1] == 0)
        {
            return null;
        }

        int count = stream.Length > TokenStreamHeader + 1 ? stream[TokenStreamHeader + 1] : -1;
        if (stream[TokenStreamHeader] != AnyTagsMatchExpression || stream.Length != TokenStreamHeader + 2 + count
            || stream.Skip(TokenStreamHeader + 2).Any(index => index >= dictionary.Length))
        {
            throw new InvalidDataException("Only tag queries that match any of their tags are read");
        }

        return [.. stream.Skip(TokenStreamHeader + 2).Select(index => dictionary[index])];
    }

    private static PropertyBag Empty(StructSchema schema) => new(schema, new Dictionary<string, object>(StringComparer.Ordinal));
}
