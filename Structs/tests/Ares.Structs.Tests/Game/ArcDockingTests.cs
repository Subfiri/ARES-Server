using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Tests.Game;

public sealed class ArcDockingTests
{
    [Theory]
    [InlineData(ArcDockingState.Landed)]
    [InlineData(ArcDockingState.Waiting)]
    [InlineData(ArcDockingState.Docking)]
    [InlineData(ArcDockingState.Docked)]
    public void What_it_is_up_to_survives_its_place_in_the_blackboard(ArcDockingState state)
    {
        byte[] value = PendulumCodec.Default.Value(ArcDockingStatus.DescriptorId, ArcDockingStatus.Values(state));
        Assert.Equal(state, ArcDockingStatus.Read(value));
        Assert.Equal(state == ArcDockingState.Docked ? 1UL : 0UL, PendulumCodec.Integer(PendulumRegistry.Descriptors[ArcDockingStatus.DescriptorId].Fields[0], value));
    }
}
