using System.Numerics;
using System.Reflection;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Game;

public sealed class ReplicationCatalogTests
{
    private static ReplicationCatalog Catalog => GameReplication.Catalog;

    [Fact]
    public void Catalog_holds_every_class_and_property()
    {
        // 298 classes with replication data plus the package, world and level classes.
        Assert.Equal(302, Catalog.Classes.Count);
        Assert.Equal(2035, Catalog.Properties.Count);
        Assert.Equal(30, Catalog.ReferenceClasses.Count);
    }

    [Fact]
    public void Remote_effect_calls_have_the_games_numbers()
    {
        string[] calls =
        [
            FunctionNames.ClientSpawnEffect,
            FunctionNames.ClientSpawnEffectDataAsset,
            FunctionNames.ClientSpawnMeleeHitEffect,
            FunctionNames.ClientSpawnProjectileImpactDetonation,
            FunctionNames.ClientSpawnSound,
            FunctionNames.ClientSpawnSoundFromActor,
            FunctionNames.ClientSpawnWeaponSound,
            FunctionNames.ClientStopWeaponSound,
        ];

        NetFieldTable table = Catalog.FieldTable(ClassPaths.RemoteEffectPlayerProxy);

        // The first two fields are the properties every component replicates.
        Assert.Equal(Enumerable.Range(2, calls.Length), calls.Select(call => table.Field(call).Index));
        Assert.Equal(2 + calls.Length, table.Count);
    }

    [Fact]
    public void Power_stations_and_signal_components_have_the_games_checksums_and_handles()
    {
        Assert.Equal(804773552U, Catalog.Class(ClassPaths.BpPowerStationC).Checksum);
        Assert.Equal(3721868352U, Catalog.Class(ClassPaths.SignalComponent).Checksum);
        Assert.Equal(Catalog.Class(ClassPaths.PreloadableEmbarkActor).Checksum, Catalog.Class(ClassPaths.BpSignalRelayTripleC).Checksum);

        PropertyLayout signal = new(Catalog, ClassPaths.SignalComponent);
        (string Path, int Handle)[] handles =
        [
            ($"{PropertyNames.Progress}.{PropertyNames.Current}", 3),
            ($"{PropertyNames.Progress}.{PropertyNames.Required}", 4),
            ($"{PropertyNames.Progress}.{PropertyNames.Satisfied}", 5),
            (PropertyNames.State, 6),
            (PropertyNames.LastStateChangeTime, 7),
        ];
        Assert.All(handles, expected => Assert.Equal(expected.Handle, signal.Command(expected.Path).Handle));
    }

    [Fact]
    public void The_actor_that_opens_the_clouds_replicates_when_it_opened_them_and_which_way_after_its_parents_members()
    {
        PropertyLayout opening = new(Catalog, ClassPaths.ReplicatedCloudDispersionActor);
        int last = opening.Command(PropertyNames.StartTimestamp).Handle;
        Assert.Equal(last + 1, opening.Command(PropertyNames.GrowthFrame).Handle);
        Assert.Equal(Catalog.Records(ClassPaths.EmbarkActor).Count + 2, Catalog.Records(ClassPaths.ReplicatedCloudDispersionActor).Count);
        Assert.Equal("float", Catalog.Properties[$"{ClassPaths.ReplicatedCloudDispersionActor}.{PropertyNames.StartTimestamp}"].CppType);
    }

    [Fact]
    public void The_sensor_of_an_arcs_mine_and_the_trail_of_its_seeker_replicate_after_their_parents_members()
    {
        PropertyLayout sensor = new(Catalog, ArcWorldHazards.MineSensorClass);
        Assert.Equal(3, sensor.Command(PropertyNames.MotionDetectionState).Handle);
        Assert.Equal(Catalog.Records(ClassPaths.ActorComponent).Count + 1, Catalog.Records(ArcWorldHazards.MineSensorClass).Count);

        PropertyLayout trail = new(Catalog, ClassPaths.TrailblazerWorldItem);
        int[] own = [trail.Command(ArcWorldHazards.TrailPoints).Handle, trail.Command(ArcWorldHazards.IgnitionTime).Handle];
        Assert.Equal(2, own.Distinct().Count());
        Assert.All(own, handle => Assert.True(handle > trail.Command(PropertyNames.MyRepSimulatePhysics).Handle));
    }

    [Fact]
    public void Ice_walls_and_their_health_component_have_the_games_checksum_and_handles()
    {
        Assert.Equal(2206514624U, Catalog.Class(ClassPaths.ActorHealthComponent).Checksum);
        string[] walls = [ClassPaths.BpIceBlockerActorGvtDoorC, ClassPaths.BpIceBlockerActorRsrDoorC, ClassPaths.BpIceBlockerActorWrhDoorC];
        Assert.All(walls, path => Assert.Equal(Catalog.Class(ClassPaths.IceBlockerActor).Checksum, Catalog.Class(path).Checksum));

        (string Path, int Handle)[] handles =
        [
            (PropertyNames.CurrentIceBlockerState, 17),
            (PropertyNames.CurrentCollisionBlockerType, 18),
            (PropertyNames.CurrentIceCracksProgress, 19),
            (PropertyNames.CurrentIceMeltingProgress, 20),
        ];
        Assert.All(walls, path =>
        {
            PropertyLayout wall = new(Catalog, path);
            Assert.All(handles, expected => Assert.Equal(expected.Handle, wall.Command(expected.Path).Handle));
            Assert.Equal(15, Catalog.FieldTable(path).Field(FunctionNames.MulticastOnHealthChanged).Index);
        });

        PropertyLayout health = new(Catalog, ClassPaths.ActorHealthComponent);
        Assert.Equal(3, health.Command($"{PropertyNames.Armor}.{PropertyNames.Health}").Handle);
        Assert.Equal(3, Catalog.FieldTable(ClassPaths.ActorHealthComponent).Field(FunctionNames.MulticastTakeDamage).Index);
    }

    [Fact]
    public void Property_references_resolve()
    {
        foreach (PropertyDefinition property in Catalog.Properties.Values)
        {
            string?[] references = [property.Inner, property.MapKey, property.MapValue, property.Underlying, .. property.Children];
            foreach (string reference in references.OfType<string>())
            {
                Assert.True(Catalog.Properties.ContainsKey(reference), $"{property.Path} refers to unknown {reference}");
            }

            Assert.Equal(property.Kind == PropertyKind.ArrayProperty, property.Inner is not null);
        }
    }

    [Fact]
    public void Struct_members_of_one_owner_are_in_layout_order()
    {
        foreach (PropertyDefinition property in Catalog.Properties.Values.Where(p => p.Children.Count > 1))
        {
            foreach (IGrouping<string, string> owner in property.Children.GroupBy(child => child[..child.LastIndexOf('.')]))
            {
                int[] order = [.. owner.Select(child => Catalog.Property(child).LayoutIndex)];
                Assert.True(order.Order().SequenceEqual(order), $"{property.Path} members of {owner.Key} are not in layout order");
            }
        }
    }

    [Fact]
    public void Every_class_derives_from_object()
    {
        foreach (string path in Catalog.Classes.Keys.Concat(Catalog.ReferenceClasses.Keys))
        {
            Assert.True(Catalog.IsA(path, ClassPaths.Object), $"{path} does not reach the root object class");
        }
    }

    [Fact]
    public void Own_properties_are_replicated_and_function_parameters_are_parameters()
    {
        foreach (ClassSchema schema in Catalog.Classes.Values)
        {
            Assert.All(schema.OwnProperties, path => Assert.True(Catalog.Property(path).Flags.HasFlag(PropertyFlags.Net), path));
            foreach (FunctionSchema function in schema.Functions)
            {
                Assert.True(function.Flags.HasFlag(FunctionFlags.Net), $"{schema.Path}.{function.Name}");
                Assert.All(function.Parameters, path => Assert.True(Catalog.Property(path).Flags.HasFlag(PropertyFlags.Parameter), path));
            }
        }
    }

    [Fact]
    public void Records_include_inherited_properties_and_array_elements()
    {
        IReadOnlyList<ReplicationRecord> records = Catalog.Records(PlayerClasses.Pawn.Class);

        Assert.Equal(38, records.Count);
        Assert.Equal(Catalog.Records(ClassPaths.Actor), records.Take(Catalog.Records(ClassPaths.Actor).Count));
        Assert.Empty(Catalog.Records(ClassPaths.World));
    }

    [Theory]
    [InlineData(typeof(ClassPaths))]
    [InlineData(typeof(StructPaths))]
    [InlineData(typeof(EnumPaths))]
    public void Path_constants_name_types_in_the_catalog(Type constants)
    {
        HashSet<string> types = [.. Catalog.Properties.Values.Select(p => p.TypePath).OfType<string>()];
        foreach (FieldInfo field in constants.GetFields())
        {
            string path = (string)field.GetValue(null)!;
            string name = path[(path.LastIndexOf('.') + 1)..].Replace("_", "", StringComparison.Ordinal);
            Assert.Equal(name, field.Name, ignoreCase: true);
            bool known = constants == typeof(ClassPaths)
                ? Catalog.Classes.ContainsKey(path) || Catalog.ReferenceClasses.ContainsKey(path)
                : types.Contains(path);
            Assert.True(known, $"{constants.Name}.{field.Name} is not in the catalog");
        }
    }

    [Fact]
    public void Script_structs_hold_the_members_the_scripts_declare()
    {
        PropertyDefinition[] structs =
        [
            .. Catalog.Properties.Values.Where(property => property is { Kind: PropertyKind.StructProperty, Children.Count: > 0, TypePath: { } path } && path.StartsWith(ScriptTypeSchemas.ScriptPackage, StringComparison.Ordinal))
                .DistinctBy(property => property.TypePath),
        ];

        Assert.NotEmpty(structs);
        Assert.All(structs, property => Assert.Equal(
            ScriptTypes.ByName["F" + property.TypePath![ScriptTypeSchemas.ScriptPackage.Length..]].Members.Select(member => member.Name),
            property.Children.Select(Catalog.Property).OrderBy(member => member.LayoutIndex).Select(member => member.Name),
            StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Script_classes_and_structs_replicate_what_the_scripts_declare()
    {
        Dictionary<string, string[]> catalog = Catalog.Classes.Values.Where(schema => InScripts(schema.Path)).ToDictionary(schema => schema.Path, schema => (string[])
        [
            .. schema.OwnProperties.Select(Catalog.Property).Select(Declaration),
            .. schema.Functions.Select(function => $"{function.Name}({string.Join(", ", function.Parameters.Select(Catalog.Property).Select(TypeOf))})"),
        ]);
        foreach (PropertyDefinition property in Catalog.Properties.Values)
        {
            if (property is { Kind: PropertyKind.StructProperty, Children.Count: > 0, TypePath: { } path } && InScripts(path))
            {
                catalog[path] = [.. property.Children.Select(Catalog.Property).OrderBy(member => member.LayoutIndex).Select(Declaration)];
            }
        }

        Assert.Equal(DeclaredReplication.ByPath.Keys.Order(StringComparer.Ordinal), catalog.Keys.Order(StringComparer.Ordinal));
        Assert.All(DeclaredReplication.ByPath, declared => Assert.Equal(declared.Value, catalog[declared.Key], StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Known_script_enums_have_the_names_and_width_the_scripts_declare()
    {
        EnumDefinition[] enums = [.. typeof(KnownEnums).GetProperties().Select(property => property.GetValue(null)).OfType<EnumDefinition>().Where(known => InScripts(known.Path))];

        Assert.NotEmpty(enums);
        Assert.All(enums, known =>
        {
            ScriptEnumDefinition declared = ScriptTypes.Enums[known.Path[ScriptTypeSchemas.ScriptPackage.Length..]];
            Assert.Equal(declared.Values.Zip(declared.Names).OrderBy(entry => entry.First).Select(entry => entry.Second), known.Names, StringComparer.OrdinalIgnoreCase);

            // A script enum gets one more value after its largest; both decide the width.
            Assert.Equal(BitOperations.Log2((uint)declared.Values.Max() + 1), BitOperations.Log2((uint)known.MaxValue));
        });
    }

    [Fact]
    public void Known_enums_are_used_by_replicated_properties()
    {
        Assert.Equal(KnownEnums.NetRole.Path, Catalog.Property("/Script/Engine.Actor.Role").TypePath);
        Assert.Equal(KnownEnums.GamePhase.Path, Catalog.Property("/Script/Angelscript.PioneerGameState.GamePhase").TypePath);
        Assert.Equal(Enum.GetValues<NetRole>().Length, KnownEnums.NetRole.Names.Count);
        Assert.Equal((int)GamePhase.NotInitialized, KnownEnums.GamePhase.MaxValue);
    }

    [Fact]
    public void Unknown_lookups_throw()
    {
        Assert.Throws<KeyNotFoundException>(() => Catalog.Class("/Script/Missing.Class"));
        Assert.Throws<KeyNotFoundException>(() => Catalog.Property("/Script/Missing.Class.Value"));
        Assert.Throws<KeyNotFoundException>(() => Catalog.IsA("/Script/Missing.Class", ClassPaths.Object));
    }

    private static bool InScripts(string path) => path.StartsWith(ScriptTypeSchemas.ScriptPackage, StringComparison.Ordinal);

    private static string Declaration(PropertyDefinition property) => $"{property.Name} {TypeOf(property)}";

    // The type of a property as DeclaredReplication names it.
    private static string TypeOf(PropertyDefinition property) => property.Kind switch
    {
        PropertyKind.BoolProperty => "bool",
        PropertyKind.Int8Property => "int8",
        PropertyKind.Int16Property => "int16",
        PropertyKind.IntProperty => "int32",
        PropertyKind.Int64Property => "int64",
        PropertyKind.UInt16Property => "uint16",
        PropertyKind.UInt32Property => "uint32",
        PropertyKind.UInt64Property => "uint64",
        PropertyKind.FloatProperty => "float",
        PropertyKind.DoubleProperty => "double",
        PropertyKind.NameProperty => "name",
        PropertyKind.StrProperty => "string",
        PropertyKind.TextProperty => "text",
        PropertyKind.SoftObjectProperty => "soft",
        PropertyKind.ByteProperty when property.TypePath is null => "uint8",
        PropertyKind.ByteProperty or PropertyKind.EnumProperty => "enum:" + property.TypePath![(property.TypePath!.LastIndexOf('.') + 1)..],
        PropertyKind.StructProperty => "struct:" + property.CppType,
        PropertyKind.ArrayProperty => $"array<{TypeOf(Catalog.Property(property.Inner!))}>",
        PropertyKind.MapProperty => $"map<{TypeOf(Catalog.Property(property.MapKey!))},{TypeOf(Catalog.Property(property.MapValue!))}>",
        _ => "object",
    };
}
