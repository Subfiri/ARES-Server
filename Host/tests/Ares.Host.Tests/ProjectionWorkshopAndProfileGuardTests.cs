using Ares.Host.Services.Identity;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="InventoryProjection"/>, <see cref="WorkshopBranch"/>,
/// and <see cref="ProfileFactory"/> input and boundary guards.
/// </summary>
public sealed class ProjectionWorkshopAndProfileGuardTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    public void InventoryProjection_StructuralId_rejects_non_positive_user_id(long invalidUserId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InventoryProjection.StructuralId(invalidUserId, "stash"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void InventoryProjection_StructuralId_rejects_blank_path(string invalidPath)
    {
        Assert.Throws<ArgumentException>(() => InventoryProjection.StructuralId(1, invalidPath));
    }

    [Fact]
    public void InventoryProjection_StructuralId_is_deterministic_guid_for_valid_inputs()
    {
        string first = InventoryProjection.StructuralId(42, "stash");
        string second = InventoryProjection.StructuralId(42, "stash");
        string other = InventoryProjection.StructuralId(42, "bonus-stash");

        Assert.Equal(first, second);
        Assert.NotEqual(first, other);
        Assert.True(Guid.TryParseExact(first, "D", out _));
    }

    [Fact]
    public void InventoryProjection_Create_and_ForOperations_reject_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => InventoryProjection.Create(null!, 1, null!));
        Assert.Throws<ArgumentNullException>(() => InventoryProjection.ForOperations(null!, 1, null!));
    }

    [Fact]
    public void WorkshopBranch_rejects_null_content_and_invalid_user_id()
    {
        static InventoryItem MakeNode(long asset, string path, IReadOnlyList<string> children) =>
            new(path, asset, 1, children, 1.0, 1.0, "", "etag", 0);

        Assert.Throws<ArgumentNullException>(() => new WorkshopBranch(null!, 1, null, false, MakeNode));
        Assert.Throws<ArgumentNullException>(() => new WorkshopBranch(null!, 0, null, false, MakeNode));
    }

    [Fact]
    public void ProfileFactory_rejects_null_dependencies()
    {
        Assert.Throws<ArgumentNullException>(() => new ProfileFactory(null!, TimeProvider.System));
        Assert.Throws<ArgumentNullException>(() => new ProfileFactory(() => throw new InvalidOperationException(), null!));
    }
}
