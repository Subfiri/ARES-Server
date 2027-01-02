using Ares.Structs.Game.Enemies;

namespace Ares.Structs.Tests.Game;

/// <summary>Which attribute sets an ARC opens with.</summary>
public sealed class ArcAttributeSetsTests
{
    [Fact]
    public void Only_these_have_a_second_set_for_their_parts() =>
        Assert.Equal([Arcs.Rocketeer, Arcs.Leaper, Arcs.Bastion, Arcs.Bombardier, Arcs.Bully, Arcs.Vaporizer],
            Arcs.All.Where(arc => ReferenceEquals(arc.AttributeSets, ArcAttributeSets.TwoPartSets)));
}
