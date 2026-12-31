using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>Where the copies of a map that gives every player their own are, and what they are called.</summary>
public sealed class LevelCopiesTests
{
    [Fact]
    public void The_places_form_a_square_around_the_middle_of_the_map()
    {
        Vector3D[] places = [.. Enumerable.Range(0, LevelCopies.OnboardingPlaces).Select(place => LevelCopies.Location(place, LevelCopies.OnboardingPlaces))];

        Assert.Equal(new Vector3D(-200000, -200000, 150000), places[0]);
        Assert.Equal(new Vector3D(-200000, -100000, 150000), places[1]);
        Assert.Equal(new Vector3D(-100000, -200000, 150000), places[5]);
        Assert.Equal(new Vector3D(0, 0, 150000), places[12]);
        Assert.Equal(places.Length, places.Distinct().Count());
    }

    [Fact]
    public void The_first_player_gets_the_last_place()
    {
        Assert.Equal(new Vector3D(200000, 200000, 150000), LevelCopies.Location(LevelCopies.FirstOnboardingPlace, LevelCopies.OnboardingPlaces));
        Assert.Equal("Instance_48", LevelCopies.StaticName(LevelCopies.FirstOnboardingPlace));
        Assert.Equal("Instance_49", LevelCopies.DynamicName(LevelCopies.FirstOnboardingPlace));
    }
}
