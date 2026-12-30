using Ares.GameDataExtract.Components;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

public sealed class CapsuleDimensionsTests
{
    [Fact]
    public void Raider_and_default_capsule_dimensions_are_finite_and_positive()
    {
        PlayerStartCapsule raider = PlayerStartCapsule.Group;
        Assert.True(double.IsFinite(raider.Radius) && raider.Radius > 0);
        Assert.True(double.IsFinite(raider.HalfHeight) && raider.HalfHeight >= raider.Radius);

        Assert.True(double.IsFinite(CapsuleComponentMembers.DefaultCapsuleRadius) && CapsuleComponentMembers.DefaultCapsuleRadius > 0);
        Assert.True(double.IsFinite(CapsuleComponentMembers.DefaultCapsuleHalfHeight)
            && CapsuleComponentMembers.DefaultCapsuleHalfHeight >= CapsuleComponentMembers.DefaultCapsuleRadius);

        ComponentReader.ValidateCapsuleShape(raider.Radius, raider.HalfHeight);
        ComponentReader.ValidateCapsuleShape(CapsuleComponentMembers.DefaultCapsuleRadius, CapsuleComponentMembers.DefaultCapsuleHalfHeight);
    }

    [Theory]
    [InlineData(-1, 44)]
    [InlineData(22, -1)]
    [InlineData(double.NaN, 44)]
    [InlineData(22, double.PositiveInfinity)]
    public void Invalid_capsule_dimensions_are_rejected(double radius, double halfHeight)
    {
        Assert.Throws<InvalidDataException>(() => ComponentReader.ValidateCapsuleShape(radius, halfHeight));
    }
}
