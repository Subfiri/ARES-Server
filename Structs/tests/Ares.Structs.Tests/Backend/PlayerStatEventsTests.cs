using Ares.Structs.Backend.Progression;

namespace Ares.Structs.Tests.Backend;

public sealed class PlayerStatEventsTests
{
    /// <summary>The client knows the two by these numbers only, and shows nothing for a mix-up.</summary>
    [Fact]
    public void Items_crafted_at_stations_and_in_raids_have_the_numbers_of_the_client()
    {
        Assert.Equal(600, PlayerStatEvents.CraftedItem);
        Assert.Equal(504, PlayerStatEvents.FieldCraftedItem);
    }
}
