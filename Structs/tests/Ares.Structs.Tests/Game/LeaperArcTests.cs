using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Tests.Game;

/// <summary>What the Leaper replicates.</summary>
public sealed class LeaperArcTests
{
    private static readonly ArcBlackboard s_leaper = Arcs.Leaper.Blackboard;

    [Fact]
    public void Its_blackboard_slots_follow_each_other_and_hold_the_variables_they_are_named_for()
    {
        int position = 0;
        foreach (PendulumVariable variable in s_leaper.InitialState)
        {
            Assert.Equal(position, variable.Position);
            position += variable.Size;
        }

        Assert.Equal(ArcDamageTable.VeryLargeDescriptorId, Descriptor(s_leaper.DamageSlot));
        Assert.Equal(ArcPartPoses.DescriptorId, Descriptor(Arcs.Leaper.PartPosesSlot!.Value));
        Assert.Equal(ArcAiState.DescriptorId, Descriptor(s_leaper.AiStateSlot));
        Assert.Equal(ArcAnimations.DescriptorId, Descriptor(LeaperArc.AnimationsSlot));
        Assert.Equal(LeaperArc.TransformDescriptorId, Descriptor(s_leaper.TransformSlot));
        return;

        static int Descriptor(int slot) => s_leaper.InitialState.Single(variable => variable.Slot == slot).DescriptorId;
    }

    [Fact]
    public void Its_transform_starts_with_the_fields_of_any_other_ARC_s()
    {
        IReadOnlyList<PendulumField> own = PendulumRegistry.Descriptors[LeaperArc.TransformDescriptorId].Fields;
        IReadOnlyList<PendulumField> other = PendulumRegistry.Descriptors[ArcTransform.DescriptorId].Fields;

        Assert.Equal(other.Take(ArcTransform.ThrusterForcesField), own.Take(ArcTransform.ThrusterForcesField));
    }

    [Fact]
    public void Its_damage_table_holds_an_entry_for_each_of_its_parts()
    {
        ArcDamageTable table = new([.. Enumerable.Range(0, 64).Select(part => new ArcDamageEntry(new Vector3D(100, 200, 300), 0.5, -0.25, -10, 60,
            ArcDamageEntry.EventIdFlag | 1, true, (byte)part, ArcDamageSeverity.Normal, ArcDamageReason.Damaged, ArcDamageType.Blunt, 1, 42))], []);

        byte[] value = PendulumCodec.Default.Value(ArcDamageTable.VeryLargeDescriptorId, table.Values(ArcDamageTable.VeryLargeDescriptorId));

        Assert.Equal(Enumerable.Range(0, 64), ArcDamageTable.FromValue(value, ArcDamageTable.VeryLargeDescriptorId).Entries.Select(entry => (int)entry.AffectedPartId));
        Assert.Throws<ArgumentException>(() => table.Values(ArcDamageTable.LargeDescriptorId));
    }
}
