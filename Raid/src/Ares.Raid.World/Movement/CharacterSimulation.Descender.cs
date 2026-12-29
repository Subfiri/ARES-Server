using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Movement;

/// <summary>
/// What a Powered Descender in use does to its holder's movement (<see cref="DescenderUse"/>): it pushes them where ordinary
/// movement takes them through the air. A slide, a roll, a knockback, a vault or a rope moves them without it.
/// </summary>
public sealed partial class CharacterSimulation
{
    // What the descender adds to the velocity of a tick that began in the air.
    private Vector3D DescenderPush(HeldItemInput? held, uint frame, Vector3D input, double seconds) =>
        held?.Descender is { } use && use.Works(frame) && State.Body is { Airborne: true } ? use.Push(frame, State.Velocity.Z, input, seconds) : default;

    // Whether a descender in use keeps a character from starting a slide: it does well above the ground. The ground is not
    // found any further down than that.
    private bool DescenderKeepsUp(HeldItemInput? held, uint frame) =>
        held?.Descender is { } use && use.Runs(frame) && State.Body is { } body
        && !(body.Ground.Supported && body.Position.Z - body.Ground.Height <= DescenderUse.SlideHeight);

    // Whether a descender blocks vaults on the tick after one it works on: on the ground, and while its holder is thrown up
    // faster than it pushes.
    private static bool DescenderBlocksVaults(DescenderUse use, CharacterState before) =>
        before.Body is not { Airborne: true } || before.Velocity.Z > use.Thrust.UpwardsAcceleration;
}
