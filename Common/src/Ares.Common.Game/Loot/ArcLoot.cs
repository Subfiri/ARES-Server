using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;

namespace Ares.Common.Game.Loot;

/// <summary>Whether and how players search destroyed ARCs, and what they find.</summary>
/// <param name="Enabled">Whether wrecks can be searched.</param>
/// <param name="OpenSeconds">Seconds from the press until the wreck opens.</param>
/// <param name="RevealDelaySeconds">Seconds from a wreck's first opening until its first item starts to reveal; none on a reopen.</param>
/// <param name="RemoveEmptiedSeconds">An emptied wreck goes the next time its age since the ARC's death reaches a multiple of this.</param>
/// <param name="Default">What an ARC without a list of its own holds.</param>
/// <param name="Arcs">What each ARC holds, by enemy type.</param>
public sealed record ArcLootSettings(bool Enabled, double OpenSeconds, double RevealDelaySeconds, double RemoveEmptiedSeconds, ArcLootList Default,
    IReadOnlyDictionary<string, ArcLootList> Arcs)
{
    /// <summary>The list of a part of an ARC's wreck: the ARC's own, else the default.</summary>
    /// <param name="enemyType">The ARC's enemy type.</param>
    /// <param name="part">Which of its searched parts: 0 for the first, the only one most ARCs have.</param>
    /// <returns>The list.</returns>
    public ArcLootList Of(string enemyType, int part = 0)
    {
        ArcLootList first = Arcs.GetValueOrDefault(enemyType, Default);
        return part == 0 ? first : first.OtherParts ?? Default;
    }
}

/// <summary>What an ARC's wreck holds: every guaranteed stack, then some of the others, each item at most once.</summary>
/// <param name="Guaranteed">The stacks every wreck holds (their weights play no part).</param>
/// <param name="ExtraStacks">How many stacks it gets on top.</param>
/// <param name="Extra">The items those are drawn from, by weight.</param>
public sealed record ArcLootList(IReadOnlyList<LootListItem> Guaranteed, LootRange ExtraStacks, IReadOnlyList<LootListItem> Extra)
{
    /// <summary>What each of its other searched parts holds, or null for the default list; no matter for an ARC with one.</summary>
    public ArcLootList? OtherParts { get; init; }

    /// <summary>Most stacks one wreck holds.</summary>
    public const int MaxStacks = 12;

    /// <summary>Draws what one wreck holds.</summary>
    /// <param name="random">Random numbers.</param>
    /// <returns>The items and their amounts, the guaranteed ones first.</returns>
    public IReadOnlyList<(ItemDefinition Item, int Amount)> Roll(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);
        List<(ItemDefinition, int)> stacks = [.. Guaranteed.Select(entry => (entry.Item, Amount(entry)))];
        List<LootListItem> left = [.. Extra.Where(entry => double.IsFinite(entry.Weight) && entry.Weight > 0)];
        for (int extra = random.Next(ExtraStacks.Min, ExtraStacks.Max + 1); extra > 0 && left.Count > 0; extra--)
        {
            double totalWeight = left.Sum(entry => entry.Weight);
            if (!double.IsFinite(totalWeight) || totalWeight <= 0)
            {
                break;
            }

            double roll = random.NextDouble() * totalWeight;
            int picked = 0;
            while (picked < left.Count - 1 && roll >= left[picked].Weight)
            {
                roll -= left[picked].Weight;
                picked++;
            }

            stacks.Add((left[picked].Item, Amount(left[picked])));
            left.RemoveAt(picked);
        }

        return stacks;

        int Amount(LootListItem entry) => random.Next(entry.Amount.Min, entry.Amount.Max + 1);
    }
}
