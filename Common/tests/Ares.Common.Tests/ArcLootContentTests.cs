using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Loot;
using Ares.Common.Testing;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Tests;

/// <summary>
/// Real-data tier: <c>arc-loot.json</c> in a content folder, resolved against the extracted game data. Skipped without
/// <see cref="RealGameData.DirectoryVariable"/>.
/// </summary>
public sealed class ArcLootContentTests : IDisposable
{
    private const string PowerCell = "DA_Item_Salvage_Mat_ARC_Core";
    private const string Alloy = "DA_Item_Salvage_Mat_ARC_Metal";
    private static readonly Lazy<LoadoutDefinitions> s_definitions = new(() => ShippedContent.Value.ItemDefinitions(RealGameData.Data));

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-arc-loot-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Shipped_content_lists_arc_loot_file()
    {
        Assert.Contains(AresContent.ArcLootFile, AresContent.FileNames);
    }

    [RealDataFact]
    public void The_shipped_content_gives_every_arc_its_own_list_and_others_the_default()
    {
        Assert.Contains(AresContent.ArcLootFile, AresContent.FileNames);
        ArcLootSettings settings = ShippedContent.Value.ArcLoot(RealGameData.Data, s_definitions.Value);
        Assert.True(settings.Enabled);
        Assert.Equal((0.5, 1.0, 30.0), (settings.OpenSeconds, settings.RevealDelaySeconds, settings.RemoveEmptiedSeconds));
        foreach (ArcClass arc in new[] { Arcs.Wasp, Arcs.Hornet, Arcs.Pop })
        {
            Assert.NotSame(settings.Default, settings.Of(arc.EnemyType));
            Assert.Equal(2, settings.Of(arc.EnemyType).Guaranteed.Count);
        }

        Assert.Same(settings.Default, settings.Of("DA_EnemyType_Unlisted"));
        Assert.Same(settings.Of(Arcs.Bastion.EnemyType).OtherParts, settings.Of(Arcs.Bastion.EnemyType, 3));
        Assert.Equal(1, settings.Of(Arcs.Bastion.EnemyType, 3).ExtraStacks.Max);
        Assert.All(settings.Arcs.Values.Append(settings.Default), list => Assert.Equal(PowerCell, list.Guaranteed[0].Item.TechnicalName));
    }

    [RealDataFact]
    public void A_wreck_holds_the_guaranteed_items_and_some_others_each_once_within_their_amounts()
    {
        ArcLootList list = ShippedContent.Value.ArcLoot(RealGameData.Data, s_definitions.Value).Of(Arcs.Wasp.EnemyType);
        HashSet<string> seen = [];
        for (int seed = 0; seed < 300; seed++)
        {
            IReadOnlyList<(ItemDefinition Item, int Amount)> stacks = list.Roll(new Random(seed));
            Assert.Equal(list.Guaranteed.Select(entry => entry.Item), stacks.Take(2).Select(stack => stack.Item));
            Assert.InRange(stacks.Count - 2, list.ExtraStacks.Min, list.ExtraStacks.Max);
            Assert.Equal(stacks.Count, stacks.Select(stack => stack.Item.TechnicalName).Distinct().Count());
            foreach ((ItemDefinition item, int amount) in stacks)
            {
                LootListItem entry = list.Guaranteed.Concat(list.Extra).Single(candidate => candidate.Item == item);
                Assert.InRange(amount, entry.Amount.Min, entry.Amount.Max);
                seen.Add(item.TechnicalName);
            }
        }

        Assert.Equal(list.Guaranteed.Count + list.Extra.Count, seen.Count);
        Assert.Equal(list.Roll(new Random(5)), list.Roll(new Random(5)));
    }

    [RealDataTheory]
    [InlineData("\"openSeconds\": 0.5", "\"openSeconds\": -1", "openSeconds is out of range")]
    [InlineData("\"removeEmptiedSeconds\": 30", "\"removeEmptiedSeconds\": 0", "removeEmptiedSeconds is out of range")]
    [InlineData("\"" + Alloy + "\"", "\"DA_Item_Nothing\"", "the game data has no item DA_Item_Nothing")]
    [InlineData("\"" + Alloy + "\"", "\"" + PowerCell + "\"", "lists " + PowerCell + " twice")]
    [InlineData("\"max\": 1 }", "\"max\": 2 }", "extraStacks must have 0 <= min <= max <= 1")]
    [InlineData("\"weight\": 2", "\"weight\": 0", "the weight of " + Alloy + " must be more than 0")]
    [InlineData("\"weight\": 2 } ]", "\"weight\": 2 } ], \"otherParts\": { \"guaranteed\": [], \"extraStacks\": { \"min\": 0, \"max\": 0 }, \"extra\": [] }", "otherParts must give 1 to 12 stacks")]
    [InlineData("DA_EnemyType_LightDrone_02", "DA_EnemyType_Nothing", "the game data has no enemy type DA_EnemyType_Nothing")]
    public void A_file_that_does_not_fit_the_game_data_is_refused(string text, string replacement, string problem)
    {
        const string List = "{ \"guaranteed\": [ { \"item\": \"" + PowerCell + "\" } ], \"extraStacks\": { \"min\": 0, \"max\": 1 }, \"extra\": [ { \"item\": \"" + Alloy + "\", \"weight\": 2 } ] }";
        const string Document = "{ \"enabled\": true, \"openSeconds\": 0.5, \"revealDelaySeconds\": 1, \"removeEmptiedSeconds\": 30, \"default\": " + List
            + ", \"arcs\": { \"DA_EnemyType_LightDrone_02\": " + List + " } }";
        Assert.Equal(0, Load(Document).Default.ExtraStacks.Min);
        Assert.Contains(problem, Assert.Throws<AresContentException>(() => Load(Document.Replace(text, replacement, StringComparison.Ordinal))).Message, StringComparison.Ordinal);
    }

    private ArcLootSettings Load(string document)
    {
        CopyShipped();
        File.WriteAllText(Path.Combine(_directory, AresContent.ArcLootFile), document);
        return AresContent.Load(_directory).ArcLoot(RealGameData.Data, s_definitions.Value);
    }

    private void CopyShipped()
    {
        foreach (string file in AresContent.FileNames)
        {
            string target = Path.Combine(_directory, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(ShippedContent.Value.Directory, file), target, overwrite: true);
        }
    }
}
