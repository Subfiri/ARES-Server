using Ares.Raid.World;

namespace Ares.Raid.Tests.World;

/// <summary>The game data the Raid loads at startup reaches its world host and every raid.</summary>
public sealed class GameDataCompositionTests
{
    [Fact]
    public void The_world_host_and_its_raids_hold_the_loaded_game_data()
    {
        RaidGameData data = TestGameData.Raid;
        RaidWorlds worlds = new(data, () => 1, random: () => 7);

        worlds.Prepare("a", [1]);

        Assert.Same(data, worlds.GameData);
        Assert.Same(data, worlds.Current!.GameData);
        Assert.Same(TestGameData.Dam, data.Map);
    }
}
