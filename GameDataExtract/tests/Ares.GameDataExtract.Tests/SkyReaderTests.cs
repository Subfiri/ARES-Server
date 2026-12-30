using Ares.Common.Maps;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Game.World;
using static Ares.GameDataExtract.Tests.PropertyBlocks;
using static Ares.GameDataExtract.Tests.SyntheticLevels;

namespace Ares.GameDataExtract.Tests;

/// <summary>How high the clouds of a map's lightings are, read from made-up levels.</summary>
public sealed class SkyReaderTests
{
    private const string MapPath = "/Game/Synthetic/Maps/Test";
    private const string Layer = "DataLayer_Rain";
    private const string LayerPackage = "/Game/Synthetic/DataLayers/Rain";

    private static readonly DataLayer[] s_layers =
        [new(Layer, $"{LayerPackage}.Rain", DataLayerRuntimeState.Unloaded), new("DataLayer_Sun", "/Game/Synthetic/DataLayers/Sun.Sun", DataLayerRuntimeState.Unloaded)];

    [Fact]
    public void The_clouds_of_a_data_layer_are_in_world_units()
    {
        KeyValuePair<string, double> clouds = Assert.Single(Read(SkyMembers.Package, SkyMembers.Clouds, new MapCell(MapPath, [Layer])));
        Assert.Equal(LayerPackage, clouds.Key);
        Assert.Equal(125000, clouds.Value);
    }

    [Fact]
    public void Another_actor_a_sky_without_clouds_and_one_that_is_always_there_say_nothing()
    {
        MapCell cell = new(MapPath, [Layer]);
        Assert.Empty(Read("/Game/Synthetic/BP_Other", SkyMembers.Clouds, cell));
        Assert.Empty(Read(SkyMembers.Package, "VolumetricAurora", cell));
        Assert.Empty(Read(SkyMembers.Package, SkyMembers.Clouds, new MapCell(MapPath, [])));
    }

    [Fact]
    public void Two_skies_in_a_data_layer_are_rejected()
    {
        MapCell cell = new(MapPath, [Layer]);
        Assert.Throws<InvalidDataException>(() => Read(SkyMembers.Package, SkyMembers.Clouds, cell, cell));
    }

    // The clouds after reading a level with one actor of a Blueprint, whose component has clouds 1.25 km up, once for each cell.
    private static IReadOnlyDictionary<string, double> Read(string blueprint, string component, params MapCell[] cells)
    {
        PackageObjectIndex cloudsClass = PackageObjectIndex.FromScriptPath(SkyMembers.CloudsClass);
        CookedPackage level = CookedPackage.Parse(SyntheticArchives.Package(MapPath,
            [
                .. WorldAndLevel,
                ("Sky_1", PersistentLevel, Import(0), 0, []),
                (component, PackageObjectIndex.FromExport(FirstExport), cloudsClass, 0, [.. Header(0), .. BitConverter.GetBytes(1.25f)]),
            ],
            importedPackages: [blueprint],
            importedHashes: [1]));
        CookedPackage type = CookedPackage.Parse(SyntheticArchives.Package(blueprint,
            [($"{blueprint[(blueprint.LastIndexOf('/') + 1)..]}_C", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath("/Script/Engine.BlueprintGeneratedClass"), 1, [])]));
        PackageCache packages = new(path => path == blueprint ? type : path == MapPath ? level : null, index => index == cloudsClass ? SkyMembers.CloudsClass : null);
        SkyReader reader = new(new MapRuleSources(packages, ScriptLayouts.Current), s_layers);
        foreach (MapCell cell in cells)
        {
            reader.ReadLevel(cell, level);
        }

        return reader.Build();
    }
}
