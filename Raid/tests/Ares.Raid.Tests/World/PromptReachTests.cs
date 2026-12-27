using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class PromptReachTests
{
    [Fact]
    public void Of_adds_distance_leeway_and_margin()
    {
        Vector3D prompt = new(100, 200, 300);
        PromptReach reach = PromptReach.Of(prompt, 150);

        Assert.Equal(prompt, reach.Prompt);
        Assert.Equal(150 + InteractionMovementParameters.DistanceLeeway + 100, reach.Distance, 6);
    }

    [Fact]
    public void Of_with_zero_prompt_distance_still_includes_leeway_and_margin()
    {
        PromptReach reach = PromptReach.Of(new Vector3D(0, 0, 0), 0);

        Assert.Equal(InteractionMovementParameters.DistanceLeeway + 100, reach.Distance, 6);
    }

    [Fact]
    public void OfLoose_adds_half_height_and_half_second_of_velocity()
    {
        Vector3D location = new(10, 20, 30);
        Vector3D velocity = new(300, 400, 0); // speed = 500 cm/s -> +250 cm
        PromptReach reach = PromptReach.OfLoose(location, velocity, 120);

        double expected = 120 + PlayerStartCapsule.Group.HalfHeight + 250 + InteractionMovementParameters.DistanceLeeway + 100;
        Assert.Equal(location, reach.Prompt);
        Assert.Equal(expected, reach.Distance, 6);
    }

    [Fact]
    public void OfLoose_at_rest_adds_only_half_height_above_Of()
    {
        Vector3D location = new(0, 0, 50);
        PromptReach stationary = PromptReach.Of(location, 100);
        PromptReach loose = PromptReach.OfLoose(location, new Vector3D(0, 0, 0), 100);

        Assert.Equal(stationary.Distance + PlayerStartCapsule.Group.HalfHeight, loose.Distance, 6);
    }

    [Fact]
    public void OfLoose_scales_symmetrically_with_negative_velocity()
    {
        Vector3D location = new(0, 0, 0);
        PromptReach positive = PromptReach.OfLoose(location, new Vector3D(100, 200, 200), 50);
        PromptReach negative = PromptReach.OfLoose(location, new Vector3D(-100, -200, -200), 50);

        Assert.Equal(positive.Distance, negative.Distance, 6);
    }

    [Fact]
    public void From_returns_euclidean_distance_in_centimetres()
    {
        PromptReach reach = PromptReach.Of(new Vector3D(10, 20, 30), 100);

        Assert.Equal(0, reach.From(new Vector3D(10, 20, 30)), 6);
        Assert.Equal(50, reach.From(new Vector3D(40, 60, 30)), 6);
        Assert.Equal(300, reach.From(new Vector3D(110, 220, 230)), 6);
    }
}
