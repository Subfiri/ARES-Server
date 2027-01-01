using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Movement;

/// <summary>
/// A zipline ride the client is on, from its attach press, while its reported hands stay on the line. The simulation does
/// not run the ride: the body follows the reports. The game measures landings during a ride only while the ride is
/// catching the rider; riding down onto the ground is not a fall.
/// </summary>
/// <param name="Line">The line ridden.</param>
/// <param name="Ticks">Ride ticks already taken.</param>
/// <param name="LetGo">Whether the rider let go of the line, which they may still be within reach of, such as at its foot.</param>
public readonly record struct ZiplineRide(ZiplineLine Line, int Ticks = 0, bool LetGo = false)
{
    /// <summary>Ticks a zipline takes to catch a character and get it going; it may hang still on the line until then.</summary>
    public const int StartTicks = 30;

    /// <summary>Whether the ride's next tick is still catching the rider onto the line, when a landing counts.</summary>
    public bool Catching => Ticks + 1 < ZiplineMovement.EntryTicks;

    /// <summary>
    /// The ride after a tick whose reported position is known: one tick on while the line still catches the rider or the
    /// hands are within the line's prompt distance of it, else over. A rider lets go with a jump; one who no longer moves along
    /// the line has let go as well, as a ride that got going always does.
    /// </summary>
    /// <param name="data">The game data: the character's capsule and the hang offset.</param>
    /// <param name="before">The reported position of the feet before the tick, if known.</param>
    /// <param name="feet">The reported position of the feet after the tick.</param>
    /// <param name="jumped">Whether the player pressed jump in the tick.</param>
    /// <returns>The ride, or null when the rider has left the line.</returns>
    public ZiplineRide? After(GameDataSet data, Vector3D? before, Vector3D feet, bool jumped)
    {
        ArgumentNullException.ThrowIfNull(data);
        Vector3D hang = ZiplineMovement.HangOffset(data);
        Vector3D hands = new(feet.X - hang.X, feet.Y - hang.Y, feet.Z + PlayerStartCapsule.Group.HalfHeight - hang.Z);
        Vector3D local = Line.Local(hands);
        double along = local.X - Math.Clamp(local.X, 0, Line.Length);
        double off = (along * along) + (local.Y * local.Y) + (local.Z * local.Z);
        bool letGo = LetGo || (jumped && !Catching) || (Ticks >= StartTicks && before is { } from && !MovesAlong(from, feet));
        return Catching || off <= ZiplineParameters.PromptDistanceMargin * ZiplineParameters.PromptDistanceMargin
            ? this with { Ticks = Ticks + 1, LetGo = letGo }
            : null;
    }

    // Whether a step goes further along the line than across it.
    private bool MovesAlong(Vector3D from, Vector3D to)
    {
        (double x, double y, double z) = (to.X - from.X, to.Y - from.Y, to.Z - from.Z);
        Vector3D line = Line.Rotation.Rotate(new Vector3D(1, 0, 0));
        double along = (x * line.X) + (y * line.Y) + (z * line.Z);
        return along * along > ((x * x) + (y * y) + (z * z)) / 2;
    }
}
