using Ares.GameDataExtract.Blueprints;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.World;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>The item a quest object gives, read from the event graph of a made-up Blueprint.</summary>
public sealed class QuestItemScriptTests
{
    private const string PackagePath = "/Game/Synthetic/BP_Safe";
    private const string Note = "DA_Item_Synthetic_Note";
    private const string NotePath = "/Game/Synthetic/" + Note;

    // Name-map indices: the package path and the names of the two exports come first.
    private const int SpawnPickup = 3;
    private const int Place = 4;

    [Fact]
    public void The_graph_gives_an_amount_of_an_item() => Assert.Equal(new QuestItemSpawn(Note, 2), Read(Give(FunctionBytes.Object(-1), Amount(2))));

    [Fact]
    public void A_class_that_does_not_name_the_function_gives_nothing() => Assert.Null(Read("Other"));

    [Fact]
    public void An_item_or_amount_that_is_no_constant_and_any_number_of_calls_but_one_are_refused()
    {
        Assert.Throws<InvalidDataException>(() => Read());
        Assert.Throws<InvalidDataException>(() => Read(Give(FunctionBytes.Object(0), Amount(1))));
        Assert.Throws<InvalidDataException>(() => Read(Give(FunctionBytes.Object(-1), FunctionBytes.Local(Place))));
        Assert.Throws<InvalidDataException>(() => Read(Give(FunctionBytes.Object(-1), Amount(1)), Give(FunctionBytes.Object(-1), Amount(1))));
    }

    private static FunctionBytes Amount(long amount) => FunctionBytes.Of(ScriptToken.Int64Constant, new FunctionBytes(BitConverter.GetBytes(amount), sizeof(long)));

    // The item, where, turned how, how many.
    private static FunctionBytes Give(FunctionBytes item, FunctionBytes amount) => FunctionBytes.Of(ScriptToken.LocalVirtualFunction,
        FunctionBytes.Name(SpawnPickup), FunctionBytes.Of(ScriptToken.ObjectConstant, item), FunctionBytes.Local(Place),
        FunctionBytes.Of(ScriptToken.RotationConstant, new FunctionBytes(new byte[3 * sizeof(double)], 3 * sizeof(double))), amount,
        FunctionBytes.Of(ScriptToken.EndFunctionParameters));

    private static QuestItemSpawn? Read(params FunctionBytes[] statements) => Read(InteractQuestMembers.SpawnPickup, statements);

    private static QuestItemSpawn? Read(string function, params FunctionBytes[] statements)
    {
        CookedPackage package = CookedPackage.Parse(SyntheticArchives.Package(PackagePath,
            [
                ("BP_Safe_C", PackageObjectIndex.Null, PackageObjectIndex.Null, 1, []),
                ($"{LootContainerBlueprintMembers.EventGraphPrefix}BP_Safe", PackageObjectIndex.FromExport(0), PackageObjectIndex.Null, 0, FunctionBytes.Export([], [.. statements, .. FunctionBytes.End])),
            ],
            importedPackages: [NotePath], importedHashes: [1], imports: [SyntheticLevels.Import(0)], extraNames: [function, "Place"]));
        CookedPackage note = CookedPackage.Parse(SyntheticArchives.Package(NotePath, [(Note, PackageObjectIndex.Null, PackageObjectIndex.Null, 1, [])]));
        return QuestItemScript.Item(new PackageCache(path => path == NotePath ? note : null, _ => null), new ExportRef(package, package.Exports[0]));
    }
}
