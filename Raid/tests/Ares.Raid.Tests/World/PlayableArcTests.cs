using Ares.Raid.World;
using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>Tests for the base playable ARC possession binding on <see cref="WorldArcs"/> and <see cref="RaidWorld"/>.</summary>
public sealed class PlayableArcTests
{
    [Fact]
    public void Possess_and_release_manage_unique_player_to_arc_bindings()
    {
        ScriptedPlayer player = new();
        RaidWorld raid = player.Raid;
        ArcClass arcClass = Arcs.All[0];
        WorldArc first = raid.Arcs.Spawn(arcClass, new Vector3D(100, 100, 200), default)!;
        WorldArc second = raid.Arcs.Spawn(arcClass, new Vector3D(500, 100, 200), default)!;
        long playerOne = player.Member.Id;
        long playerTwo = playerOne + 1;

        Assert.False(raid.IsArcPossessed(first));
        Assert.Null(raid.ArcPossessor(first));
        Assert.Null(raid.PossessedArc(playerOne));

        ArcPossession binding = raid.PossessArc(playerOne, first)!;
        Assert.NotNull(binding);
        Assert.Equal(playerOne, binding.PlayerId);
        Assert.Equal(first.Index, binding.ArcIndex);
        Assert.Equal(first.Guid, binding.ArcGuid);
        Assert.True(raid.IsArcPossessed(first));
        Assert.Equal(playerOne, raid.ArcPossessor(first));
        Assert.Equal(first, raid.PossessedArc(playerOne));
        Assert.Single(raid.Arcs.Possessions);

        // Idempotent for the same player and same ARC.
        Assert.Same(binding, raid.PossessArc(playerOne, first));

        // Refused when another player already possesses the ARC, or player already possesses another ARC.
        Assert.Null(raid.PossessArc(playerTwo, first));
        Assert.Null(raid.PossessArc(playerOne, second));
        Assert.Null(raid.PossessArc(0, second));

        // Release by player id frees both lookups.
        Assert.True(raid.ReleaseArc(playerOne));
        Assert.False(raid.ReleaseArc(playerOne));
        Assert.False(raid.IsArcPossessed(first));
        Assert.Null(raid.PossessedArc(playerOne));
        Assert.Empty(raid.Arcs.Possessions);

        // Release by ARC reference also works.
        Assert.NotNull(raid.PossessArc(playerTwo, second));
        Assert.True(raid.ReleaseArc(second));
        Assert.False(raid.ReleaseArc(second));
        Assert.False(raid.IsArcPossessed(second));
    }

    [Fact]
    public void ReleaseHolds_releases_possessed_arc_for_disconnecting_player()
    {
        ScriptedPlayer player = new();
        RaidWorld raid = player.Raid;
        WorldArc arc = raid.Arcs.Spawn(Arcs.All[0], new Vector3D(100, 100, 200), default)!;

        Assert.NotNull(raid.PossessArc(player.Member.Id, arc));
        Assert.True(raid.IsArcPossessed(arc));

        raid.ReleaseHolds(player.Member.Id);

        Assert.False(raid.IsArcPossessed(arc));
        Assert.Null(raid.PossessedArc(player.Member.Id));
    }
}
