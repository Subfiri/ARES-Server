using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;

namespace Ares.GameDataExtract.Tests;

/// <summary>Effects that derive from another Blueprint effect, as those of the fruit derive from one for all food.</summary>
public sealed class GameplayEffectReaderTests
{
    private const string Food = "/Game/GE_Food";
    private const string Fruit = "/Game/GE_Fruit";
    private const string GeneratedClass = "/Script/Engine.BlueprintGeneratedClass";
    private const string UnknownClass = "/Script/Test.Effect";

    private static readonly byte[] s_trailer = new byte[4];

    [Fact]
    public void An_effect_has_the_values_of_the_effect_it_derives_from_unless_it_stores_its_own()
    {
        (GameplayEffectReader reader, ExportRef fruit) = Reader(
            [.. PropertyBlocks.Header(3, 6), .. Scalable(1.25f), .. Stamina(5)],
            [.. PropertyBlocks.Header(6), .. Stamina(20)]);

        Assert.True(reader.Knows(fruit));
        Assert.Equal(GameplayEffectSchemas.GameplayEffectClass, reader.BaseClass(fruit));
        GameplayEffectDefinition effect = reader.Read(fruit);
        Assert.Equal(($"{Fruit}.GE_Fruit_C", GameplayEffectDurationPolicy.Instant, 1.25), (effect.EffectClass, effect.DurationPolicy, effect.Period));
        GameplayEffectModifier given = Assert.Single(effect.Modifiers);
        Assert.Equal((PropertyNames.Stamina, 20.0), (given.Attribute, given.Coefficient));
    }

    [Fact]
    public void An_effect_that_stores_nothing_does_what_the_effect_it_derives_from_does()
    {
        (GameplayEffectReader reader, ExportRef fruit) = Reader([.. PropertyBlocks.Header(6), .. Stamina(5)], PropertyBlocks.Header());

        Assert.Equal(5, Assert.Single(reader.Read(fruit).Modifiers).Coefficient);
    }

    [Theory]
    [InlineData(GameplayEffectSchemas.GameplayEffectClass, true)]
    [InlineData(UnknownClass, false)]
    public void An_effect_over_one_with_components_or_of_an_unknown_class_is_refused(string script, bool component)
    {
        (GameplayEffectReader reader, ExportRef fruit) = Reader(PropertyBlocks.Header(), PropertyBlocks.Header(), script, component);

        Assert.False(reader.Knows(fruit));
        Assert.Throws<InvalidDataException>(() => reader.Read(fruit));
    }

    // The effect of a fruit over that of all food, with the members their class default objects store.
    private static (GameplayEffectReader Reader, ExportRef Fruit) Reader(byte[] food, byte[] fruit, string script = GameplayEffectSchemas.GameplayEffectClass, bool component = false)
    {
        PackageObjectIndex foodClass = new((ulong)PackageObjectKind.PackageImport << 62);
        Dictionary<string, CookedPackage> packages = new(StringComparer.Ordinal)
        {
            [Food] = Effect(Food, "GE_Food", Native(script), food, [], component),
            [Fruit] = Effect(Fruit, "GE_Fruit", foodClass, fruit, [Food], false),
        };
        string[] scripts = [script, GeneratedClass, GameplayEffectSchemas.AssetTagsComponentClass];
        PackageCache cache = new(packages.GetValueOrDefault, scripts.ToDictionary(Native).GetValueOrDefault);
        ItemSources sources = new(cache, AssetRegistry.Parse(SyntheticLootScripts.EmptyRegistry()), ScriptLayouts.Current);
        return (new GameplayEffectReader(sources), new ExportRef(packages[Fruit], packages[Fruit].Exports[0]));
    }

    private static CookedPackage Effect(string path, string name, PackageObjectIndex super, byte[] defaults, string[] imported, bool component)
    {
        // Its own properties, the super class (the first import), no children, no members.
        byte[] type = [.. PropertyBlocks.Header(), .. new byte[4], .. BitConverter.GetBytes(-1), .. new byte[16]];
        (string, PackageObjectIndex, PackageObjectIndex, ulong, byte[])[] exports =
        [
            ($"{name}_C", PackageObjectIndex.Null, Native(GeneratedClass), 1, type),
            ($"Default__{name}_C", PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 2, [.. defaults, .. s_trailer]),
            ("AssetTags", PackageObjectIndex.FromExport(1), Native(GameplayEffectSchemas.AssetTagsComponentClass), 0, [.. PropertyBlocks.Header(), .. s_trailer]),
        ];
        return CookedPackage.Parse(SyntheticArchives.Package(path, component ? exports : exports[..2], importedPackages: imported, importedHashes: [1], imports: [super],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = super }));
    }

    private static PackageObjectIndex Native(string path) => PackageObjectIndex.FromScriptPath(path);

    /// <summary>One modifier that adds to the stamina: its attribute's name, and the value of its magnitude.</summary>
    private static byte[] Stamina(float amount) =>
    [
        .. BitConverter.GetBytes(1), .. PropertyBlocks.Header(0, 2), .. PropertyBlocks.Header(0), .. PropertyBlocks.String(PropertyNames.Stamina),
        .. PropertyBlocks.Header(1), .. Scalable(amount),
    ];

    private static byte[] Scalable(float value) => [.. PropertyBlocks.Header(0), .. BitConverter.GetBytes(value)];
}
