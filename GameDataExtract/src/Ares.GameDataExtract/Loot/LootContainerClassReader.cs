using System.Globalization;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;
using B = Ares.Structs.Game.Loot.LootContainerBlueprintMembers;

namespace Ares.GameDataExtract.Loot;

/// <summary>
/// Reads how a loot container class is searched (<see cref="LootContainerClass"/>) from its Blueprint chain, from
/// <see cref="LootContainerBlueprintMembers.BaseBlueprint"/> down to the class. Each Blueprint's class default holds its
/// component templates as differences from its parent's; they are applied parent first over the class defaults
/// (<see cref="LootInteractionDefaults"/>):
/// <list type="bullet">
/// <item>the search interaction and the item container, script components decoded against their script chains (scene
/// part included);</item>
/// <item>the root and socket meshes, static mesh components whose scene part is read from the end of their blocks (a
/// template whose scene part cannot be read leaves that component unreadable);</item>
/// <item>the quest component, which must decode: the interactions a search counts as.</item>
/// </list>
/// The prompt location is the interaction's location through its attach chain in the root's space; the search location
/// is that location floored to <see cref="LootContainerBlueprintMembers.SearchLocationStep"/>; the prompt distances come
/// from the standard preset (stationary while the character is immobilized). The actor class is the nearest script class
/// of the container actor's chain that declares replicated members. The open delay follows <see cref="LootOpenDelay"/>:
/// the lid settings come from the Blueprints' class defaults, the lid curve from the first track of the last lid animation
/// template that sets the tracks; both are read only up to the members they need. A buried container
/// (<see cref="BuriedLootClasses"/>) has a base Blueprint of its own and an interaction that digs it up, and is searched where
/// it is once it has come up.
/// </summary>
internal sealed class LootContainerClassReader
{
    private const int MaxChainLength = 16;
    private const string ClassSuffix = "_C";
    private const string DefaultPrefix = "Default__";

    private static readonly string[] s_parts = [B.InteractionComponent, B.ItemContainerComponent, B.QuestComponent, B.RootComponent, B.SocketMeshComponent];

    private static readonly Dictionary<string, string> s_partClasses = new(StringComparer.Ordinal)
    {
        [B.InteractionComponent] = B.InteractionClassPath,
        [B.ItemContainerComponent] = B.ItemContainerClassPath,
        [B.QuestComponent] = B.QuestClassPath,
        [B.RootComponent] = StaticMeshComponentMembers.ClassPath,
        [B.SocketMeshComponent] = StaticMeshComponentMembers.ClassPath,
    };

    private readonly PackageCache _packages;
    private readonly ClassSchemas _classes;
    private readonly StructSchema _animation;
    private readonly StructSchema _interaction;
    private readonly StructSchema _container;
    private readonly StructSchema _quest;
    private readonly ScriptTypeSchemas _schemas;
    private readonly IReadOnlyList<string> _interactionTypes;
    private readonly IReadOnlyList<string> _presets;
    private readonly string _scriptActor;

    /// <summary>
    /// A reader over <paramref name="packages"/> with the script chains of <paramref name="schemas"/> and the enums and
    /// classes of <paramref name="layouts"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">A script class or enum the reader needs is missing.</exception>
    public LootContainerClassReader(PackageCache packages, ScriptLayouts layouts, ScriptTypeSchemas schemas)
    {
        _packages = packages;
        _classes = new ClassSchemas(packages, schemas.ForPath);
        _animation = schemas.Of(B.AnimationScriptClass);
        _interaction = schemas.Of(B.InteractionScriptClass);
        _container = schemas.Of(ItemContainerComponentMembers.ScriptClass);
        _quest = schemas.Of(B.QuestScriptClass);
        _schemas = schemas;

        // A renamed member would otherwise read as an empty list.
        if (layouts.ReflectedChain(B.QuestScriptClass, out _).All(member => member.Name != B.Quests))
        {
            throw new InvalidDataException($"The script class chain of {B.QuestScriptClass} has no member {B.Quests}");
        }

        _interactionTypes = layouts.Enum(B.InteractionTypeEnum).Names;
        _presets = layouts.Enum(B.PromptDistancePresetEnum).Names;
        _scriptActor = ScriptLayouts.ScriptPackage + B.ScriptActor[1..];
        ActorClass = ReplicatedActorClass(layouts);
    }

    /// <summary>The replication layout every container actor uses.</summary>
    private string ActorClass { get; }

    /// <summary>The nearest script class of the container actor's chain that declares replicated members.</summary>
    private static string ReplicatedActorClass(ScriptLayouts layouts) => layouts.Chain(B.ScriptActor, out _)
        .Select(type => ScriptLayouts.ScriptPackage + type.Name[1..])
        .FirstOrDefault(path => GameReplication.Catalog.Classes.GetValueOrDefault(path) is { OwnProperties.Count: > 0 })
        ?? throw new InvalidDataException($"No class of the chain of {B.ScriptActor} declares replicated members");

    /// <summary>Reads the container class at <paramref name="classPath"/> (<c>Package.Name_C</c>).</summary>
    /// <exception cref="InvalidDataException">The class is not a container Blueprint, or a template the row needs does not decode.</exception>
    public LootContainerClass Read(string classPath)
    {
        List<(CookedPackage Package, ZenExport Class)> chain = BlueprintChain(classPath);
        Templates templates = new() { Buried = chain[0].Package.Name == BuriedLootClasses.BaseBlueprint };
        foreach ((CookedPackage package, ZenExport type) in chain)
        {
            Dictionary<string, ZenExport> parts = Parts(package, type);
            foreach (string part in s_parts)
            {
                ZenExport export = parts.GetValueOrDefault(part) ?? throw new InvalidDataException($"{package.Name}: no {part} template");
                templates.Classes[part] = _packages.ScriptPath(export.Class) ?? throw new InvalidDataException($"{package.Name}: {part} is not of a script class");
            }

            Merge(templates.Interaction, package, PropertyReader.ReadExport(package, parts[B.InteractionComponent], _interaction, B.ScriptComponentTrailer));
            Merge(templates.Container, package, PropertyReader.ReadExport(package, parts[B.ItemContainerComponent], _container, B.ScriptComponentTrailer));
            MergeInteractions(templates, package, PropertyReader.ReadExport(package, parts[B.QuestComponent], _quest, B.ScriptComponentTrailer));
            templates.Restock = LootRestockScript.Wait(_packages, package, type) ?? templates.Restock;
            MergeActor(templates, package, ClassDefault(package, type));
            if (templates.Buried)
            {
                ZenExport dig = parts.GetValueOrDefault(BuriedLootClasses.DigInteraction) ?? throw new InvalidDataException($"{package.Name}: no {BuriedLootClasses.DigInteraction} template");
                templates.Classes[BuriedLootClasses.DigInteraction] = BuriedLootClasses.DigInteractionClass;
                Merge(templates.Dig, package, PropertyReader.ReadExport(package, dig, _schemas.Of(BuriedLootClasses.DigScriptClass), B.ScriptComponentTrailer));
            }

            if (parts.GetValueOrDefault(B.AnimationComponent) is { } animation)
            {
                MergeLid(templates, package, animation);
            }

            foreach (string mesh in (string[])[B.RootComponent, B.SocketMeshComponent])
            {
                MergeMesh(templates, mesh, package, parts[mesh]);
            }
        }

        foreach ((string part, string expected) in s_partClasses)
        {
            if (templates.Classes[part] != expected)
            {
                throw new InvalidDataException($"{classPath}: {part} is a {templates.Classes[part]}");
            }
        }

        return Row(classPath, templates);
    }

    private LootContainerClass Row(string classPath, Templates templates)
    {
        Dictionary<string, Dictionary<string, object?>> values = new(StringComparer.Ordinal)
        {
            [B.InteractionComponent] = templates.Interaction,
            [B.ItemContainerComponent] = templates.Container,
            [B.RootComponent] = templates.Meshes[B.RootComponent],
            [B.SocketMeshComponent] = templates.Meshes[B.SocketMeshComponent],
            [BuriedLootClasses.DigInteraction] = templates.Dig,
        };
        Dictionary<string, string?> parents = values.ToDictionary(pair => pair.Key, pair => pair.Value.GetValueOrDefault(ScriptTypeSchemas.AttachParent) as string, StringComparer.Ordinal);
        if (parents[B.RootComponent] is { } rootParent)
        {
            throw new InvalidDataException($"{classPath}: the root is attached to {rootParent}");
        }

        if (!templates.Unreadable.Contains(B.SocketMeshComponent) && parents[B.SocketMeshComponent] != B.RootComponent)
        {
            throw new InvalidDataException($"{classPath}: the socket mesh is attached to {parents[B.SocketMeshComponent] ?? "nothing"}");
        }

        foreach (string part in (string[])[B.InteractionComponent, B.ItemContainerComponent])
        {
            if (values[part].GetValueOrDefault(ScriptTypeSchemas.AttachSocketName) is string { Length: > 0 } socket && socket != CookedPackage.NoneName)
            {
                throw new InvalidDataException($"{classPath}: {part} is attached to a socket");
            }
        }

        Vector3D point = Relative(values[B.InteractionComponent]).Location;
        string? parent = parents[B.InteractionComponent];
        while (parent is not null && parent != B.RootComponent)
        {
            if (!values.TryGetValue(parent, out Dictionary<string, object?>? parentValues) || templates.Unreadable.Contains(parent))
            {
                throw new InvalidDataException($"{classPath}: the interaction is attached to {parent}");
            }

            point = TransformPoint(Relative(parentValues), point);
            parent = parents[parent];
        }

        if (parent != B.RootComponent)
        {
            throw new InvalidDataException($"{classPath}: the interaction's attach chain does not reach the root");
        }

        if (templates.Buried && !Value(templates.Actor, BuriedLootClasses.SingleItem, false))
        {
            point = point with { Z = point.Z + BuriedLootClasses.Depth };
        }

        Dictionary<string, object?> interaction = templates.Interaction;
        string preset = interaction.ContainsKey(B.PromptDistancePreset)
            ? EnumName(_presets, Value<byte>(interaction, B.PromptDistancePreset, 0))
            : LootInteractionDefaults.PromptDistancePreset;
        (double standing, double stationary) = preset switch
        {
            B.StandardPreset => (InteractionMovementParameters.StandardPromptDistance, InteractionMovementParameters.StationaryPromptDistance),
            B.CustomPreset when Value(interaction, B.CustomPromptDistances, InteractionMovementParameters.StandardPromptDistance) is var custom => (custom, custom),
            _ => throw new InvalidDataException($"{classPath}: prompt distance preset {preset}"),
        };

        byte type = Value(interaction, B.InteractionType, (byte)LootInteractionDefaults.InteractionType);
        double hold = Seconds(interaction, B.HoldDuration, LootInteractionDefaults.HoldSeconds);
        bool useLid = Value(templates.Actor, B.UseLidAnimationForOpenDelay, LootInteractionDefaults.UsesLidAnimationForOpenDelay);
        float? lidEnd = useLid && templates.LidCurve is { } curve
            ? CurveKeyReader.LatestKeyTime(curve.Package, curve.Export, AnimationFormats.TranslateRotateCurveTrailer)
            : null;
        double openDelay = LootOpenDelay.Seconds(useLid, Value(templates.Actor, B.MinOpenDelay, LootInteractionDefaults.MinOpenDelaySeconds), lidEnd,
            Value(interaction, B.WaitDelayOnFirstOpen, LootInteractionDefaults.OpenDelaySeconds));
        bool immobilized = Value(interaction, B.ForceImmobilize, InteractionMovementParameters.LootSearchImmobilizes)
            || (type < _interactionTypes.Count && _interactionTypes[type] == B.ContinuousInteraction);
        string package = classPath[..classPath.LastIndexOf('.')];
        LootAcquisitionMethod acquisition = Acquisition(classPath, interaction);
        return new LootContainerClass(
            new ArchetypeClass(classPath, $"{package}.{DefaultPrefix}{classPath[(classPath.LastIndexOf('.') + 1)..]}"),
            ActorClass,
            Components(templates.Classes, parents),
            new Vector3D(PositiveZero(point.X), PositiveZero(point.Y), PositiveZero(point.Z)),
            new Vector3D(Floor(point.X), Floor(point.Y), Floor(point.Z)),
            interaction.GetValueOrDefault(B.AnimationContainer) as string,
            Seconds(interaction, B.AlignmentTime, InteractionMovementParameters.DefaultAlignmentSeconds),
            hold,
            openDelay,
            Value(interaction, B.EquipRaiderTool, LootInteractionDefaults.EquipsRaiderTool),
            immobilized || hold > 0 ? stationary : standing,
            immobilized ? stationary : standing,
            Value(templates.Container, ItemContainerComponentMembers.ItemLimit, LootInteractionDefaults.SlotCount),
            interaction.GetValueOrDefault(B.RequiredSkill) as string,
            interaction.GetValueOrDefault(B.BreachItems) as string,
            templates.Interactions)
        {
            Acquisition = acquisition,
            DispenserLocations = acquisition == LootAcquisitionMethod.Dispenser ? DispenserLocations(classPath, interaction) : null,
            HoldsEverySearch = !Value(interaction, B.DisableHoldAfterFirstOpen, LootInteractionDefaults.DisablesHoldAfterFirstOpen),
            ResetSeconds = templates.Restock switch
            {
                null => null,
                string variable => Convert.ToDouble(templates.Actor.GetValueOrDefault(variable) ?? throw new InvalidDataException($"{classPath}: no value of {variable}"), CultureInfo.InvariantCulture),
                { } seconds => Convert.ToDouble(seconds, CultureInfo.InvariantCulture),
            },
            HiddenOnceCollected = Value(templates.Actor, B.InstantLoot, false),
            TakeOnly = !Value(templates.Actor, B.PlayersCanDepositItems, LootInteractionDefaults.PlayersCanDepositItems),
        };
    }

    /// <summary>How the search gives the contents; the loot screen when no template sets it.</summary>
    private static LootAcquisitionMethod Acquisition(string classPath, Dictionary<string, object?> interaction)
    {
        LootAcquisitionMethod method = (LootAcquisitionMethod)Value(interaction, B.AcquisitionMethod, (byte)LootAcquisitionMethod.LootUi);
        return Enum.IsDefined(method) ? method : throw new InvalidDataException($"{classPath}: loot acquisition method {method}");
    }

    /// <summary>The places the contents of a dispenser fall from.</summary>
    private static Vector3D[] DispenserLocations(string classPath, Dictionary<string, object?> interaction) =>
        interaction.GetValueOrDefault(B.DispenserLocations) is object[] { Length: > 0 } places
            ? [.. places.Cast<Vector3D>()]
            : throw new InvalidDataException($"{classPath}: a dispenser without places its contents fall from");

    /// <summary>
    /// The components the client knows by name, in the order the container sends them: each replicated component (the
    /// interaction, the item container, the quest component, what digs a buried one up), then its attach parents not listed yet.
    /// </summary>
    private static LootContainerComponent[] Components(Dictionary<string, string> classes, Dictionary<string, string?> parents)
    {
        List<string> order = [];
        foreach (string replicated in ((string[])[B.InteractionComponent, B.ItemContainerComponent, B.QuestComponent, BuriedLootClasses.DigInteraction]).Where(classes.ContainsKey))
        {
            for (string? part = replicated; part is not null && !order.Contains(part); part = parents.GetValueOrDefault(part))
            {
                order.Add(part);
            }
        }

        return [.. order.Select(part => new LootContainerComponent(part, classes[part], parents.GetValueOrDefault(part)))];
    }

    /// <summary>[(package, class export)] from the base Blueprint down to the class.</summary>
    private List<(CookedPackage Package, ZenExport Class)> BlueprintChain(string classPath)
    {
        List<(CookedPackage, ZenExport)> chain = [];
        string packageName = classPath[..classPath.LastIndexOf('.')];
        while (true)
        {
            CookedPackage package = _packages.Load(packageName) ?? throw new InvalidDataException($"{packageName} is not in the game archives");
            string name = packageName[(packageName.LastIndexOf('/') + 1)..] + ClassSuffix;
            ZenExport type = package.Exports.SingleOrDefault(export => export.Name == name && export.Outer.IsNull)
                ?? throw new InvalidDataException($"{packageName}: no class export {name}");
            chain.Add((package, type));
            if (type.Super.Kind == PackageObjectKind.ScriptImport)
            {
                chain.Reverse();
                return (chain[0].Item1.Name, _packages.ScriptPath(type.Super)) is var root
                    && (root == (B.BaseBlueprint, _scriptActor) || root == (BuriedLootClasses.BaseBlueprint, ScriptLayouts.ScriptPackage + BuriedLootClasses.ScriptActor[1..]))
                    ? chain
                    : throw new InvalidDataException($"{classPath} is not a Blueprint of {B.BaseBlueprint}");
            }

            packageName = (_packages.Resolve(package, type.Super) ?? throw new InvalidDataException($"{packageName}: the super class cannot be resolved")).Package.Name;
            if (chain.Count > MaxChainLength)
            {
                throw new InvalidDataException($"{classPath}: the Blueprint chain is too long");
            }
        }
    }

    /// <summary>The subobjects of the class default of <paramref name="type"/>, by name.</summary>
    private static Dictionary<string, ZenExport> Parts(CookedPackage package, ZenExport type)
    {
        return package.ChildrenOf(ClassDefault(package, type).Index).ToDictionary(export => export.Name, StringComparer.Ordinal);
    }

    /// <summary>The class default object of <paramref name="type"/>.</summary>
    private static ZenExport ClassDefault(CookedPackage package, ZenExport type)
    {
        string name = DefaultPrefix + type.Name;
        return package.Exports.SingleOrDefault(export => export.Name == name && export.Outer.IsNull)
            ?? throw new InvalidDataException($"{package.Name}: no class default {name}");
    }

    /// <summary>
    /// Applies the lid settings, whether players can put items in, whether the container disappears and the variable that
    /// holds its reset time, as a Blueprint's class default stores them.
    /// </summary>
    private void MergeActor(Templates templates, CookedPackage package, ZenExport archetype)
    {
        Dictionary<string, object?> values = templates.Actor;
        string[] names = [B.UseLidAnimationForOpenDelay, B.MinOpenDelay, B.PlayersCanDepositItems, B.InstantLoot, .. templates.Restock is string variable ? [variable] : Array.Empty<string>(),
            .. templates.Buried ? [BuriedLootClasses.SingleItem] : Array.Empty<string>()];
        PropertyBag own = SchemaPrefix.Read(package, archetype, _classes.ForObject(new ExportRef(package, archetype)), names);
        foreach (string name in names)
        {
            if (own.Contains(name))
            {
                values[name] = own.Get<object>(name);
            }
        }
    }

    /// <summary>Applies the tracks a lid animation template stores: the curve asset of the first track, or none without tracks.</summary>
    private void MergeLid(Templates templates, CookedPackage package, ZenExport export)
    {
        if (_packages.ScriptPath(export.Class) != B.AnimationClassPath)
        {
            throw new InvalidDataException($"{package.Name}: {B.AnimationComponent} is not a {B.AnimationClassPath}");
        }

        PropertyBag own = SchemaPrefix.Read(package, export, _animation, [B.AnimationTracks]);
        if (!own.Contains(B.AnimationTracks))
        {
            return;
        }

        templates.LidCurve = own.Get<object[]>(B.AnimationTracks) switch
        {
            [] => null,
            [PropertyBag first, ..] when first.Get(B.TrackCurve, new ObjectReference(0)) is { IsNull: false } curve
                => _packages.Reference(package, curve.Value) ?? throw new InvalidDataException($"{package.Name}: the lid curve is a script object"),
            _ => throw new InvalidDataException($"{package.Name}: the first lid animation track plays no curve"),
        };
    }

    /// <summary>Applies the interactions a quest component template lists, by asset name: a stored list replaces the parent's.</summary>
    private static void MergeInteractions(Templates templates, CookedPackage package, PropertyBag own)
    {
        if (own.Contains(B.Quests))
        {
            templates.Interactions =
            [
                .. own.Get<object[]>(B.Quests)
                    .Select(quest => ItemSources.ImportedPackage(package, (ObjectReference)quest))
                    .Select(path => path[(path.LastIndexOf('/') + 1)..]),
            ];
        }
    }

    /// <summary>Applies a template's own values; references become the attach parent's name, the animation set's path and the names of the other assets.</summary>
    private void Merge(Dictionary<string, object?> values, CookedPackage package, PropertyBag own)
    {
        foreach (string name in own.Names)
        {
            object value = own.Get<object>(name);
            values[name] = name switch
            {
                ScriptTypeSchemas.AttachParent => AttachName(package, (ObjectReference)value),
                B.AnimationContainer => _packages.Reference(package, ((ObjectReference)value).Value)?.Path,
                B.RequiredSkill or B.BreachItems => _packages.Reference(package, ((ObjectReference)value).Value)?.Export.Name,
                B.CustomPromptDistances => ((PropertyBag)value).Get(B.PromptDistance, Value(values, name, InteractionMovementParameters.StandardPromptDistance)),
                _ => value,
            };
        }
    }

    private void MergeMesh(Templates templates, string part, CookedPackage package, ZenExport export)
    {
        SceneMembers scene;
        try
        {
            scene = ScenePart.Read(package, export, StaticMeshComponentMembers.ScenePart, NativeTail.StaticMesh);
        }
        catch (InvalidDataException)
        {
            templates.Unreadable.Add(part);
            return;
        }

        Dictionary<string, object?> values = templates.Meshes[part];
        if (scene.Socket is { } socket && socket != CookedPackage.NoneName)
        {
            templates.Unreadable.Add(part);
        }

        if (scene.Location is { } location)
        {
            values[ScriptTypeSchemas.RelativeLocation] = location;
        }

        if (scene.Rotation is { } rotation)
        {
            values[ScriptTypeSchemas.RelativeRotation] = rotation;
        }

        if (scene.Scale is { } scale)
        {
            values[ScriptTypeSchemas.RelativeScale3D] = scale;
        }

        if (scene.Parent is { } reference)
        {
            values[ScriptTypeSchemas.AttachParent] = AttachName(package, new ObjectReference(reference));
        }
    }

    /// <summary>The name of the component an attach parent reference names: a subobject of a class default, or <see langword="null"/> for none.</summary>
    private string? AttachName(CookedPackage package, ObjectReference reference)
    {
        if (reference.IsNull)
        {
            return null;
        }

        ExportRef target = _packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{package.Name}: a component is attached to a script object");
        return target.Export.Outer is { Kind: PackageObjectKind.Export } outer
               && target.Package.Exports[outer.ExportIndex] is { Outer.IsNull: true } owner && owner.Name.StartsWith(DefaultPrefix, StringComparison.Ordinal)
            ? target.Export.Name
            : throw new InvalidDataException($"{package.Name}: a component is attached to {target.Path}");
    }

    private static (Vector3D Location, Rotator Rotation, Vector3D Scale) Relative(Dictionary<string, object?> values)
    {
        return (values.GetValueOrDefault(ScriptTypeSchemas.RelativeLocation) as Vector3D? ?? default,
            values.GetValueOrDefault(ScriptTypeSchemas.RelativeRotation) as Rotator? ?? default,
            values.GetValueOrDefault(ScriptTypeSchemas.RelativeScale3D) as Vector3D? ?? Vector3D.One);
    }

    /// <summary><paramref name="point"/> scaled, rotated (pitch, yaw, roll in degrees) and moved by a relative transform.</summary>
    private static Vector3D TransformPoint((Vector3D Location, Rotator Rotation, Vector3D Scale) transform, Vector3D point)
    {
        const double Radians = Math.PI / 180.0;
        double pitch = transform.Rotation.Pitch * Radians;
        double yaw = transform.Rotation.Yaw * Radians;
        double roll = transform.Rotation.Roll * Radians;
        double sp = Math.Sin(pitch);
        double cp = Math.Cos(pitch);
        double sy = Math.Sin(yaw);
        double cy = Math.Cos(yaw);
        double sr = Math.Sin(roll);
        double cr = Math.Cos(roll);
        double[] x = [cp * cy, cp * sy, sp];
        double[] y = [(sr * sp * cy) - (cr * sy), (sr * sp * sy) + (cr * cy), -sr * cp];
        double[] z = [-((cr * sp * cy) + (sr * sy)), (cy * sr) - (cr * sp * sy), cr * cp];
        double px = point.X * transform.Scale.X;
        double py = point.Y * transform.Scale.Y;
        double pz = point.Z * transform.Scale.Z;
        double[] location = [transform.Location.X, transform.Location.Y, transform.Location.Z];
        return new Vector3D(At(0), At(1), At(2));

        double At(int i) => location[i] + (px * x[i]) + (py * y[i]) + (pz * z[i]);
    }

    private static double Floor(double value) => PositiveZero(Math.Floor(value / B.SearchLocationStep) * B.SearchLocationStep);

    /// <summary>The value with a zero always positive (the tables never hold −0).</summary>
    private static double PositiveZero(double value) => value == 0 ? 0.0 : value;

    /// <summary>The name of entry <paramref name="value"/> of an enum with the entry names <paramref name="names"/>, or the number when it has none.</summary>
    private static string EnumName(IReadOnlyList<string> names, byte value) => value < names.Count ? names[value] : $"{value}";

    /// <summary>The value a template set for <paramref name="name"/>, or the class default <paramref name="fallback"/>.</summary>
    private static T Value<T>(Dictionary<string, object?> values, string name, T fallback)
    {
        if (!values.TryGetValue(name, out object? value))
        {
            return fallback;
        }

        return value is T typed ? typed : throw new InvalidDataException($"{name} holds a {value?.GetType().Name}, not a {typeof(T).Name}");
    }

    /// <summary>The float a template set for <paramref name="name"/> (see <see cref="LootNumbers.Single"/>), or <paramref name="fallback"/>.</summary>
    private static double Seconds(Dictionary<string, object?> values, string name, double fallback)
    {
        return values.ContainsKey(name) ? LootNumbers.Single(Value(values, name, 0f)) : fallback;
    }

    /// <summary>The component values of a class, applied parent Blueprint first.</summary>
    private sealed class Templates
    {
        /// <summary>Whether the container lies buried.</summary>
        public bool Buried { get; init; }

        public Dictionary<string, string> Classes { get; } = new(StringComparer.Ordinal);

        /// <summary>The values of the interaction that digs a buried container up.</summary>
        public Dictionary<string, object?> Dig { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, object?> Interaction { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, object?> Container { get; } = new(StringComparer.Ordinal);

        /// <summary>The settings of the class defaults.</summary>
        public Dictionary<string, object?> Actor { get; } = new(StringComparer.Ordinal);

        /// <summary>The wait before the container is given back (<see cref="LootRestockScript.Wait"/>).</summary>
        public object? Restock { get; set; }

        /// <summary>The curve asset of the first lid animation track, or <see langword="null"/> without tracks.</summary>
        public ExportRef? LidCurve { get; set; }

        /// <summary>Asset names of the interactions a search counts as.</summary>
        public IReadOnlyList<string> Interactions { get; set; } = [];

        public Dictionary<string, Dictionary<string, object?>> Meshes { get; } = new(StringComparer.Ordinal)
        {
            [B.RootComponent] = new Dictionary<string, object?>(StringComparer.Ordinal),
            [B.SocketMeshComponent] = new Dictionary<string, object?>(StringComparer.Ordinal),
        };

        public HashSet<string> Unreadable { get; } = new(StringComparer.Ordinal);
    }
}
