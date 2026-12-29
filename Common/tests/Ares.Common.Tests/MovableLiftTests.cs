using System.Text.Json;
using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>The lifts as the game data stores them (<see cref="MovableLift"/>).</summary>
public sealed class MovableLiftTests
{
    [Fact]
    public void Lifts_replicate_like_the_bridges_and_are_none_of_them()
    {
        Assert.Equal(MovableBridgeClasses.BridgeClass, MovableLiftClasses.PlatformClass);
        Assert.NotEqual(MovableLiftClasses.PlatformButton, MovableLiftClasses.BaseButton);
        Assert.Empty(MovableLiftClasses.Lifts.Intersect(MovableLiftClasses.OtherLifts));
        Assert.Empty(MovableBridgeClasses.Bridges.Intersect(MovableLiftClasses.Lifts.Concat(MovableLiftClasses.OtherLifts)));
    }

    [Fact]
    public void Lift_table_path_and_json_round_trip()
    {
        Assert.EndsWith("lifts.json", MapTables.Lifts("MountainCompound_P"), StringComparison.Ordinal);

        BunkerInteraction press = new(StandardInteractionType.Press, 0, 0.5, null);
        MovableLift original = new("/Game/Map/CellA", "BP_MovablePlatform_MastLift_C_1", "Condition", MovablePlatformState.End, 8.5,
            new LiftButton(new Vector3D(100, 200, 300), new Vector3D(100, 200, 1300), press, true),
            new LiftButton(new Vector3D(150, 200, 300), new Vector3D(150, 200, 300), press, false));

        string json = JsonSerializer.Serialize(original, GameDataJsonContext.Default.MovableLift);
        Assert.Equal(original, JsonSerializer.Deserialize(json, GameDataJsonContext.Default.MovableLift));
    }
}
