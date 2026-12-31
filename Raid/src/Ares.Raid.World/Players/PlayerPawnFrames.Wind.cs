using Ares.Raid.World.Movement;

namespace Ares.Raid.World.Players;

/// <content>
/// The wind that moves the character. Its client works out the wind of a storm and of the Frigate itself, for as long as the frames
/// name the map condition: without it none moves the character.
/// </content>
internal sealed partial class PlayerPawnFrames
{
    // Whether the newest frame kept the wind off the character.
    private bool _shelteredShown;

    // Whether the raid has a wind that must not move the character: nothing pushes an invulnerable one.
    private static bool OutOfWind(RaidWorld raid, RaidPlayer member) => member.Invulnerable && (raid.Hazards.Wind is not null || raid.Frigate is not null);

    // A character's movement in the wind where it is, or without any.
    private static PawnMotion InWind(PawnMotion motion, RaidWorld raid, bool sheltered, double world) => motion with
    {
        Wind = sheltered ? null : raid.Hazards.WindOn(motion.Position, world),
        OnFrigateRound = !sheltered && raid.Frigate?.WindOn(motion.Position, world, null) is not null,
    };
}
