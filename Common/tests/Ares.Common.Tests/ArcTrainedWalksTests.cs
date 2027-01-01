using System.Text.Json;
using Ares.Common.GameData;

namespace Ares.Common.Tests;

/// <summary>The ways of walking ARCs learned.</summary>
public sealed class ArcTrainedWalksTests
{
    private const string Arc = "/Game/Arcs/C_Walker.C_Walker_C";

    private static readonly ArcTrainedWalk s_walk = new("INF_W_Walk", Arc, ArcTrainedGait.Walk, false, [64, 128], [1024, 22], 200, 700, 15, new ArcWalkAhead(600, 800, null),
        [new ArcPaceSense(500, true, false)], new ArcWalkSight(120, 10, 2000, 4, 0, [new ArcWalkCone(default, default, -180, 180, 90, 170)]), new ArcWalkDrives(120000, 35000, 7e6, 1.3, true, 0.13, 8000));

    [Fact]
    public void A_walk_is_found_by_its_ARC_and_knows_how_many_weights_it_has()
    {
        ArcTrainedWalks walks = Walks(s_walk, s_walk with { Name = "INF_W_Sprint", Gait = ArcTrainedGait.Sprint });

        Assert.Equal(2, walks.ByClass[Arc].Count());
        Assert.Empty(walks.ByClass["/Game/Other.Other_C"]);
        Assert.Equal(22, s_walk.Actions);
        Assert.Equal((7 * 64) + (65 * 128) + (329 * 1024) + (1025 * 22), s_walk.WeightCount());
    }

    [Fact]
    public void A_walk_that_makes_no_sense_is_refused()
    {
        Assert.Throws<GameDataException>(() => Walks(s_walk, s_walk));
        Assert.Throws<GameDataException>(() => Walks(s_walk with { ArcClass = "/Game/Other.Other_C" }));
        Assert.Throws<GameDataException>(() => Walks(s_walk with { Layers = [1024, 0] }));
        Assert.Throws<GameDataException>(() => Walks(s_walk with { Senses = [new ArcPaceSense(0, true, false)] }));
        Assert.Throws<GameDataException>(() => Walks(s_walk with { Ahead = new ArcWalkAhead(800, 600, null) }));
        Assert.Throws<GameDataException>(() => Walks(s_walk with { Drives = s_walk.Drives with { Seconds = 0 } }));
        Assert.Throws<GameDataException>(() => Walks(s_walk with { Drives = s_walk.Drives with { Swing1 = 0 } }));
        Assert.Throws<GameDataException>(() => Walks(s_walk with { Drives = s_walk.Drives with { Grip = new ArcWalkGrip(2, 1) } }));
        Assert.Throws<GameDataException>(() => Walks(s_walk with { Senses = [new ArcTurnPaceSense(0, 10)] }));
    }

    [Fact]
    public void What_only_some_walks_decide_is_kept_out_of_the_data_of_the_others()
    {
        ArcTrainedWalk gripping = s_walk with { Senses = [new ArcTurnPaceSense(360, 10)], Drives = s_walk.Drives with { Swing1 = 100, Grip = new ArcWalkGrip(0.2, 2) } };
        string plain = JsonSerializer.Serialize(s_walk, GameDataJsonContext.Default.ArcTrainedWalk);
        string more = JsonSerializer.Serialize(gripping, GameDataJsonContext.Default.ArcTrainedWalk);

        Assert.DoesNotContain("grip", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("swing1", plain, StringComparison.Ordinal);
        ArcTrainedWalk read = JsonSerializer.Deserialize(more, GameDataJsonContext.Default.ArcTrainedWalk)!;
        Assert.Equal((gripping.Drives, gripping.Senses[0]), (read.Drives, read.Senses[0]));
    }

    private static ArcTrainedWalks Walks(params ArcTrainedWalk[] walks) => new([.. walks], new ArcWalkers([ArcWalkersTests.Walker()], ArcWalkersTests.Damage()));
}
