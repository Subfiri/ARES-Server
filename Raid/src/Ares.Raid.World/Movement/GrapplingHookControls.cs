using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Movement;

/// <summary>
/// What a client's input says of its own Grappling Hook. The client allows each use of the item in hand by the state its
/// hook was in after the tick before, so the two bits together name that state.
/// </summary>
public enum GrappleReport : byte
{
    /// <summary>The frame has no weapon controls.</summary>
    None = 0,

    /// <summary>Only the primary use is allowed: no hook is out and the raider does not aim.</summary>
    Stowed = 1,

    /// <summary>Only the secondary use is allowed: the hook flies.</summary>
    Flying = 2,

    /// <summary>Both are allowed: the hook holds on to something, or the raider aims.</summary>
    Holding = 3,

    /// <summary>Neither is allowed: the hook comes back, or the item cannot be used at all.</summary>
    Retracting = 4,
}

/// <summary>The Grappling Hook in hand on one tick.</summary>
/// <param name="Usable">Whether it is not worn out.</param>
/// <param name="UseStarted">Whether its primary use starts with the tick: a press counts once the hand has settled.</param>
public readonly record struct GrapplingHookInHand(bool Usable, bool UseStarted);

/// <summary>The Grappling Hook controls of one tick, as the item reads them.</summary>
/// <param name="InHand">The item in hand and not being put away, or null.</param>
/// <param name="FireDown">Whether the primary use is held.</param>
/// <param name="SecondaryPressed">Whether the secondary use went down with this frame.</param>
/// <param name="Report">What the client says of its hook.</param>
/// <param name="Direction">The movement input as a world direction.</param>
/// <param name="Yaw">Control heading in radians.</param>
/// <param name="Pitch">Control pitch in radians, positive up.</param>
public readonly record struct GrapplingHookControls(GrapplingHookInHand? InHand, bool FireDown, bool SecondaryPressed, GrappleReport Report, Vector3D Direction,
    double Yaw, double Pitch)
{
    /// <summary>The unit vector the camera looks along.</summary>
    public Vector3D Aim
    {
        get
        {
            if (!double.IsFinite(Yaw) || !double.IsFinite(Pitch))
            {
                return new Vector3D(1, 0, 0);
            }

            (double sinYaw, double cosYaw) = Math.SinCos(Yaw);
            (double sinPitch, double cosPitch) = Math.SinCos(Pitch);
            return new Vector3D(cosPitch * cosYaw, cosPitch * sinYaw, sinPitch);
        }
    }

    /// <summary>Reads the controls from a frame's weapon input.</summary>
    /// <param name="inHand">The item in hand and not being put away, or null.</param>
    /// <param name="weapon">The frame's weapon controls, if it has them.</param>
    /// <param name="direction">The movement input as a world direction.</param>
    /// <param name="yaw">Control heading in radians.</param>
    /// <param name="pitch">Control pitch in radians, positive up.</param>
    /// <returns>The controls.</returns>
    public static GrapplingHookControls From(GrapplingHookInHand? inHand, WeaponInput? weapon, Vector3D direction, double yaw, double pitch) =>
        new(inHand, weapon?.FireDown ?? false, weapon?.AnySecondaryPressed ?? false, weapon switch
        {
            null => GrappleReport.None,
            { AllowPrimary: true, AllowSecondary: false } => GrappleReport.Stowed,
            { AllowPrimary: false, AllowSecondary: true } => GrappleReport.Flying,
            { AllowPrimary: true } => GrappleReport.Holding,
            _ => GrappleReport.Retracting,
        }, direction, yaw, pitch);
}
