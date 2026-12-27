using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>Focused unit tests for <see cref="CosmeticBranches"/>.</summary>
public sealed class CosmeticBranchesTests
{
    [Fact]
    public void Null_cosmetics_produces_empty_branches()
    {
        CosmeticBranches branches = new(
            rules: null!,
            cosmetics: null,
            structure: (_, _, _) => throw new InvalidOperationException("No nodes should be built for null cosmetics."));

        Assert.Empty(branches.Items);
        Assert.False(branches.Contains("inst-1"));
        Assert.False(branches.Contains(string.Empty));
    }

    [Fact]
    public void Equip_with_no_moves_returns_same_cosmetics_and_no_changes()
    {
        CosmeticBranches branches = new(
            rules: null!,
            cosmetics: null,
            structure: (_, _, _) => throw new InvalidOperationException("No nodes should be built."));
        PlayerCosmetics cosmetics = new(
            Owned: [1, 2],
            Equipped: new Dictionary<long, long> { [10] = 1 }.AsReadOnly());
        List<string> displaced = [];

        PlayerCosmetics? result = branches.Equip(cosmetics, [], displaced, out bool changed);

        Assert.Same(cosmetics, result);
        Assert.False(changed);
        Assert.Empty(displaced);
    }

    [Fact]
    public void Equip_returns_null_when_item_is_not_in_branches()
    {
        CosmeticBranches branches = new(
            rules: null!,
            cosmetics: null,
            structure: (_, _, _) => throw new InvalidOperationException("No nodes should be built."));
        PlayerCosmetics cosmetics = new(
            Owned: [1],
            Equipped: new Dictionary<long, long>().AsReadOnly());
        List<string> displaced = [];
        SetItemParents move = new("missing-item", ["missing-slot"]);

        PlayerCosmetics? result = branches.Equip(cosmetics, [move], displaced, out bool changed);

        Assert.Null(result);
        Assert.False(changed);
        Assert.Empty(displaced);
    }
}
