using Ares.Structs.Game.Enemies;

namespace Ares.Structs.Tests.Game;

public sealed class CometArcTests
{
    private static readonly ArcBlackboard s_comet = CometArc.Class.Blackboard;

    [Fact]
    public void Its_slots_hold_the_typed_variables()
    {
        Assert.Equal(Enumerable.Range(0, 9), s_comet.InitialState.Select(variable => variable.Slot));
        Assert.Equal(ArcDamageTable.DescriptorId, Descriptor(s_comet.DamageSlot));
        Assert.Equal(ArcTurretAim.DescriptorId, Descriptor(s_comet.TurretAimSlot));
        Assert.Equal(ArcDebrisList.DescriptorId, Descriptor(s_comet.DebrisSlot));
        Assert.Equal(ArcAiState.DescriptorId, Descriptor(s_comet.AiStateSlot));
        Assert.Equal(ArcAnimations.DescriptorId, Descriptor(CometArc.AnimationsSlot));
        Assert.Equal(ArcHeadTransform.DescriptorId, Descriptor(s_comet.TransformSlot));
        Assert.Equal(ArcExplosions.DescriptorId, Descriptor(CometArc.ExplosionsSlot));

        // Each variable starts where the one before it ends.
        Assert.All(s_comet.InitialState.Zip(s_comet.InitialState.Skip(1)), pair => Assert.Equal(pair.First.Position + pair.First.Size, pair.Second.Position));
        return;

        static int Descriptor(int slot) => Assert.Single(s_comet.InitialState, variable => variable.Slot == slot).DescriptorId;
    }

    [Fact]
    public void Its_abilities_have_their_own_ids_and_states()
    {
        Assert.NotEqual(CometAbilities.SelfDestructCapabilityId, CometAbilities.Ram.CapabilityId);
        AbilityStates ram = CometAbilities.Ram.States;
        CapabilityStatePath[] states = [ram.WindUp, ram.Ready, ram.Active, ram.Success, ram.Failure, ram.Ending, ram.EndingFailed, ram.WindDown, ram.WindDownFailed, ram.Idle];
        Assert.Equal(states.Length, states.Select(state => string.Join('.', state.Levels)).Distinct().Count());
    }
}
