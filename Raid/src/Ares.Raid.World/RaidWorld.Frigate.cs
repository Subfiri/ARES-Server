using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Loot;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>What raiders use aboard the raid's Frigate. Nothing of it is there for them before the ship has come down.</content>
public sealed partial class RaidWorld
{
    // Keeps what is drawn for the containers aboard apart from the map's wrecks.
    private const int FrigateContainerSalt = 0x4C6F6F74;

    /// <summary>The loot containers aboard the Frigate, or null in a raid without any. Used on the game loop only.</summary>
    public HuskStates? FrigateContainers { get; }

    /// <summary>How clients get those, or null in a raid without any.</summary>
    public FrigateContainerCatalog? FrigateContainerCatalog { get; }

    // The containers aboard at their places in this raid's world. What the map says about a place counts for its loot like anywhere else.
    private HuskStates? FillFrigate(Husks? containers, LootValueAreas lootValues, int seed)
    {
        if (Frigate is not { } frigate || containers is null)
        {
            return null;
        }

        Husks placed = containers with
        {
            Placed =
            [
                .. containers.Placed.Select(container => container with
                {
                    Cell = frigate.LevelPackage,
                    Searches = [.. container.Searches.Select(search => new HuskPlace(frigate.InWorld(search.Location), search.Yaw + frigate.Pose.Yaw))],
                }),
            ],
        };
        return HuskStates.Of(placed, ActiveDataLayers, seed ^ FrigateContainerSalt,
            (kind, container, place, random) => FillHatch(container.LootType, kind.Class, container.SlotCount, lootValues.At(place), random));
    }

    /// <summary>The doors aboard the Frigate that open by themselves, or null in a raid without any. Used on the game loop only.</summary>
    public FrigateDoors? FrigateDoors { get; }

    // The doors aboard at their places in this raid's world. Clients get their states with those of everything else aboard, so
    // without these the doors stay as the ship's level has them.
    private FrigateDoors? HangDoors(IReadOnlyList<FrigateDoor>? doors)
    {
        if (Frigate is not { Devices: { } devices } frigate || doors is null)
        {
            return null;
        }

        return new FrigateDoors(doors.Select(InPlace), RaiderIn, InTheWay) { Show = devices.ShowDoor, HasPower = devices.HasPower };

        FrigateDoor InPlace(FrigateDoor door) => door with
        {
            Door = door.Door with { StopsClosing = door.Door.StopsClosing is { } stop ? stop with { Box = Placed(stop.Box) } : null },
            Sensors = [.. door.Sensors.Select(Placed)],
        };

        TriggerBox Placed(TriggerBox box) => box with { Center = frigate.InWorld(box.Center), Rotation = frigate.InWorld(box.Rotation) };
    }

    // The ship at its place, with all that comes and goes aboard.
    private Arrival ArrivalOf(RoundFrigate frigate) =>
        FrigateDoors is null ? frigate.Arrival : frigate.Arrival with { Parts = [.. frigate.Arrival.Parts, FrigateDoors] };

    // Whether a living player touches a box.
    private bool RaiderIn(TriggerBox box) =>
        Players.Any(player => player is { Left: false, Departed: false, Vitals.IsDead: false, Motion: { } motion } && box.Touches(motion.Motion.Position, PlayerStartCapsule.Group));
}
