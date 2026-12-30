using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Tests.Game;

public sealed class ArcHeadTransformTests
{
    [Fact]
    public void A_transform_reads_back_as_it_was_written()
    {
        ArcHeadTransform written = new(PendulumRotations.FromYaw(0.5, ArcHeadTransform.RotationField), new Vector3D(300, 0, 0), new Vector3D(0, 2, 0),
            new Vector3D(1000, -2000, 300), new Rotator(-30, 200, 180), 90, 7);
        byte[] bytes = Bytes(written);
        ArcHeadTransform read = ArcHeadTransform.Read(bytes);
        PendulumField right = PendulumRegistry.Descriptors[ArcHeadTransform.DescriptorId].Fields[ArcHeadTransform.RightTurnField];

        Assert.Equal(written.Rotation, read.Rotation);
        Assert.Equal(7, read.SurfaceTrackMoverId);
        Assert.InRange(read.Location.Y, -2000.1, -1999.9);
        Assert.InRange(read.Head.Yaw, -160.8, -159.2);
        Assert.InRange(read.Head.Pitch, -30.8, -29.2);
        Assert.Equal(0, read.Head.Roll);
        Assert.InRange(read.LeftTurn, 89.2, 90.8);
        Assert.InRange(ArcHeadTransform.TurnRange.Value(PendulumCodec.Integer(right, bytes)), -90.8, -89.2);
    }

    /// <summary>The halves of the ball roll against each other to turn it, twice as far as its head turns.</summary>
    /// <param name="yaw">Where the head looks.</param>
    /// <param name="spawnYaw">Where it looked at first.</param>
    /// <param name="turn">How far the left half has turned.</param>
    [Theory]
    [InlineData(30, 30, 0)]
    [InlineData(50, 30, -40)]
    [InlineData(-10, 30, 80)]
    [InlineData(-170, 170, -40)]
    [InlineData(210, 30, 0)]
    public void The_left_half_rolls_forward_to_turn_right(double yaw, double spawnYaw, double turn) =>
        Assert.Equal(turn, ArcHeadTransform.LeftTurnAt(yaw, spawnYaw), 9);

    [Fact]
    public void An_arc_at_rest_that_looks_ahead_sends_nothing()
    {
        ArcHeadTransform rest = new(ArcHeadTransform.RotationField.Default, default, default, default, default, 0, 0);

        Assert.Empty(rest.Values());
        Assert.Equal(0, ArcHeadTransform.Read(PendulumCodec.Default.DefaultValue(ArcHeadTransform.DescriptorId)).SurfaceTrackMoverId);
    }

    [Fact]
    public void A_mover_id_outside_its_field_is_refused()
    {
        ArcHeadTransform transform = new(ArcHeadTransform.RotationField.Default, default, default, default, default, 0, ArcGroundTransform.MaxSurfaceTrackMoverId);
        Assert.Throws<ArgumentException>(transform.Values);
        Assert.Throws<ArgumentException>(() => (transform with { SurfaceTrackMoverId = -1 }).Values());
    }

    private static byte[] Bytes(ArcHeadTransform transform) => PendulumCodec.Default.Value(ArcHeadTransform.DescriptorId, transform.Values());
}
