using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;

namespace Ares.GameDataExtract.Tests;

public sealed class PropertyValuesTests
{
    [Fact]
    public void ObjectReference_IsNull_only_for_zero()
    {
        Assert.True(new ObjectReference(0).IsNull);
        Assert.False(new ObjectReference(1).IsNull);
        Assert.False(new ObjectReference(-1).IsNull);
    }

    [Fact]
    public void SoftObjectPath_formats_null_package_asset_and_subpath_forms()
    {
        Assert.True(SoftObjectPath.Null.IsNull);
        Assert.Equal("", SoftObjectPath.Null.Path);

        SoftObjectPath packageOnly = new("/Game/Items/DA_Item", CookedPackage.NoneName, "");
        Assert.False(packageOnly.IsNull);
        Assert.Equal("/Game/Items/DA_Item", packageOnly.Path);

        SoftObjectPath withAsset = new("/Game/Items/DA_Item", "DA_Item", "");
        Assert.Equal("/Game/Items/DA_Item.DA_Item", withAsset.Path);

        SoftObjectPath withSubPath = new("/Game/Items/DA_Item", "DA_Item", "SubObj");
        Assert.Equal("/Game/Items/DA_Item.DA_Item:SubObj", withSubPath.Path);
    }

    [Fact]
    public void Empty_and_null_sentinels_have_expected_defaults()
    {
        Assert.Equal(TextHistory.None, TextValue.Empty.History);
        Assert.Equal("", TextValue.Empty.Namespace);
        Assert.Equal("", TextValue.Empty.Key);
        Assert.Equal("", TextValue.Empty.Source);

        Assert.Empty(FieldPathValue.Null.Path);
        Assert.True(FieldPathValue.Null.Owner.IsNull);
    }
}
