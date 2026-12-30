using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>
/// The use of a Powered Descender as the movement reads it. Once it pushes, it does so on every tick its holder began in the
/// air. Its upward push is a little weaker than the fall acceleration, so the holder keeps the fall speed they had when they
/// opened it, or nearly.
/// </summary>
/// <param name="Thrust">What it does.</param>
/// <param name="Start">The tick the use started on.</param>
/// <param name="PushesFrom">The first tick it pushes on, after its activation delay.</param>
/// <param name="Last">The last tick of the use; the highest number while nothing has ended it.</param>
public readonly record struct DescenderUse(PoweredDescender Thrust, uint Start, uint PushesFrom, uint Last)
{
    /// <summary>Height above the ground over which a character who uses one starts no slide.</summary>
    public const double SlideHeight = 100;

    /// <summary>Whether it is used on a tick.</summary>
    /// <param name="frame">The tick's input frame.</param>
    /// <returns>Whether it is.</returns>
    public bool Runs(uint frame) => frame >= Start && frame <= Last;

    /// <summary>Whether it works on a tick: it takes power and pushes a holder in the air.</summary>
    /// <param name="frame">The tick's input frame.</param>
    /// <returns>Whether it does.</returns>
    public bool Works(uint frame) => frame >= PushesFrom && frame <= Last;

    /// <summary>What it adds to the velocity of a holder in the air on a tick it works on.</summary>
    /// <param name="frame">The tick's input frame.</param>
    /// <param name="fallSpeed">The holder's vertical velocity before the tick.</param>
    /// <param name="input">The movement input as a world direction, whose length is its strength.</param>
    /// <param name="seconds">Duration of the tick.</param>
    /// <returns>The velocity it adds.</returns>
    public Vector3D Push(uint frame, double fallSpeed, Vector3D input, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            return default;
        }

        double used = (frame - Start + 1) * PawnBlackboard.TickSeconds;
        double upwards = Math.Min(Thrust.UpwardsAcceleration + (Thrust.UpwardsAccelerationPerSecond * used * Share(fallSpeed)), Thrust.MaxUpwardsAcceleration);
        double inputX = double.IsFinite(input.X) ? input.X : 0;
        double inputY = double.IsFinite(input.Y) ? input.Y : 0;
        return new Vector3D(inputX * Thrust.SidewaysAcceleration * seconds, inputY * Thrust.SidewaysAcceleration * seconds, upwards * seconds);
    }

    // The share of its growth that counts: all of it in a fall, little for a character that does not fall yet.
    private double Share(double fallSpeed) =>
        !double.IsFinite(fallSpeed) || !double.IsFinite(Thrust.SlowFallVelocity) || Thrust.SlowFallVelocity == 0
            ? 1
            : 1 + ((Thrust.SlowFallShare - 1) * Math.Clamp((fallSpeed - Thrust.SlowFallVelocity) / -Thrust.SlowFallVelocity, 0, 1));
}
