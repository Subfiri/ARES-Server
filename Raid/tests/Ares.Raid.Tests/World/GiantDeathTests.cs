using Ares.Raid.World.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>What clients are told of the hits a giant takes in a long fight, and of its death at the end of one.</summary>
public sealed class GiantDeathTests
{
    private const uint Shooter = 7;

    // More hits than the number of a part's changes goes up to.
    private const int LongFight = 300;

    // More hits than any giant survives.
    private const int TooMany = 5000;

    [Theory]
    [InlineData("queen", false)]
    [InlineData("queen", true)]
    [InlineData("matriarch", false)]
    [InlineData("matriarch", true)]
    public void After_hundreds_of_hits_clients_still_notice_each_one_and_the_death(string type, bool byOperator)
    {
        WalkerYard yard = Yard(type);
        ArcHealth health = yard.Arcs.Health(yard.Arc)!;
        int frame = health.Model.FramePartId;
        string core = health.Model.Parts[QueenArc.CorePartId].Bone;
        (byte frameNumber, byte coreNumber) = (0, 0);
        int hits = 0;
        while (!yard.Arcs.IsWreck(yard.Arc))
        {
            Assert.InRange(hits, 0, TooMany);
            if (byOperator && hits > LongFight)
            {
                Assert.True(yard.Arcs.Kill(yard.Arc));
            }
            else
            {
                yard.Arcs.Shoot(yard.Arc, core, ArcDamageSamples.FerroI, ArcDamageSamples.Close, default, Shooter);
                hits++;
                Assert.NotEqual(coreNumber, Entry(health, QueenArc.CorePartId).ReplicationCounter);
                coreNumber = Entry(health, QueenArc.CorePartId).ReplicationCounter;
            }

            Assert.NotEqual(frameNumber, Entry(health, frame).ReplicationCounter);
            frameNumber = Entry(health, frame).ReplicationCounter;
        }

        Assert.True(hits > LongFight);
        ArcDamageEntry death = Entry(health, frame);
        Assert.Equal((ArcDamageReason.Destroyed, 0.0, Shooter), (death.Reason, death.CurrentHealth, death.Instigator));

        // Who gets to see her only now is shown her alive first, and has to notice the death that follows too.
        ArcDamageTable opened = ArcDamageTable.FromValue(yard.Arcs.OpenState(yard.Arc)[yard.Arc.Class.Blackboard.DamageSlot].Value);
        Assert.NotEqual(death.ReplicationCounter, opened.Entries.Single(entry => entry.AffectedPartId == frame).ReplicationCounter);
    }

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void An_operator_leaves_the_same_wreck_as_a_gun(string type)
    {
        WalkerYard commanded = Yard(type);
        Assert.True(commanded.Arcs.Kill(commanded.Arc));
        WalkerYard shot = Yard(type);
        string body = shot.Arcs.Health(shot.Arc)!.Model.Parts[QueenArc.FramePartId].Bone;
        for (int hits = 0; hits < TooMany && !shot.Arcs.IsWreck(shot.Arc); hits++)
        {
            shot.Arcs.Shoot(shot.Arc, body, ArcDamageSamples.FerroI, ArcDamageSamples.Close, default, Shooter);
        }

        Assert.True(shot.Arcs.IsWreck(shot.Arc));
        Assert.Equal(Broken(commanded), Broken(shot));
        ArcDamageEntry entry = Assert.Single(commanded.Arcs.Health(commanded.Arc)!.Table.Entries);
        ArcDamageEntry last = Assert.Single(shot.Arcs.Health(shot.Arc)!.Table.Entries);
        Assert.Equal((entry.AffectedPartId, entry.Reason, entry.CurrentHealth, entry.FromOriginalSource, entry.DamageType),
            (last.AffectedPartId, last.Reason, last.CurrentHealth, last.FromOriginalSource, last.DamageType));
    }

    private static WalkerYard Yard(string type)
    {
        WalkerYard yard = new(type == Arcs.Queen.Name ? Arcs.Queen : Arcs.Matriarch, shutIn: false, WalkerYard.CallsNoOne);
        yard.Run(1);
        return yard;
    }

    private static ArcDamageEntry Entry(ArcHealth health, int part) => health.Table.Entries.Single(entry => entry.AffectedPartId == part);

    private static IEnumerable<int> Broken(WalkerYard yard)
    {
        ArcHealth health = yard.Arcs.Health(yard.Arc)!;
        return health.Model.Parts.Select(part => part.PartId).Where(health.IsBroken);
    }
}
