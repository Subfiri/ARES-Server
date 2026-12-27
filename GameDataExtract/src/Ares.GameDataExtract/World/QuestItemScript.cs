using System.Collections.Immutable;
using Ares.GameDataExtract.Blueprints;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Finds the item an object gives in the event graph of its Blueprint (<see cref="InteractQuestMembers.SpawnPickup"/>). Most objects
/// have a component that gives it (<see cref="InteractQuestMembers.ItemSpawnClassPath"/>); some do it there instead.
/// </summary>
internal static class QuestItemScript
{
    // The arguments: the item, where to put it, how it is turned, how many.
    private const int ItemArgument = 0;
    private const int AmountArgument = 3;

    /// <summary>The item the event graph of <paramref name="type"/>, a Blueprint class, gives.</summary>
    /// <param name="packages">The packages.</param>
    /// <param name="type">The class.</param>
    /// <returns>The item; null when the class names no function that gives one.</returns>
    /// <exception cref="InvalidDataException">The class names the function, but its graph does not call it exactly once with a constant item and amount.</exception>
    public static QuestItemSpawn? Item(PackageCache packages, ExportRef type)
    {
        CookedPackage package = type.Package;
        if (!package.Header.Names.Contains(InteractQuestMembers.SpawnPickup))
        {
            return null;
        }

        ZenExport? graph = package.ChildrenOf(type.Export.Index)
            .FirstOrDefault(export => export.Name.StartsWith(LootContainerBlueprintMembers.EventGraphPrefix, StringComparison.Ordinal));
        ImmutableArray<ScriptExpression>[] calls = graph is null ? [] :
        [
            .. BlueprintFunction.Read(new ExportRef(package, graph)).SelectMany(Flat)
                .Where(expression => expression is { Token: ScriptToken.VirtualFunction or ScriptToken.LocalVirtualFunction, Value: InteractQuestMembers.SpawnPickup })
                .Select(call => call.Operands),
        ];
        return calls switch
        {
            [{ Length: > AmountArgument } arguments] when arguments[ItemArgument] is { Token: ScriptToken.ObjectConstant, Value: ScriptReference item }
                && arguments[AmountArgument] is { Token: ScriptToken.Int64Constant, Value: long amount } && packages.Reference(package, item.Value) is { } found =>
                new QuestItemSpawn(found.Export.Name, checked((int)amount)),
            _ => throw new InvalidDataException($"{type.Path} gives an item in a way that cannot be read ({calls.Length} calls)"),
        };
    }

    private static IEnumerable<ScriptExpression> Flat(ScriptExpression expression) => expression.Operands.SelectMany(Flat).Prepend(expression);
}
