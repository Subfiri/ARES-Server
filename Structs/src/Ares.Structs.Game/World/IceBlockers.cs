using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>Stage of an <c>AIceBlockerActor</c> in the game (<c>EIceBlockerState</c>).</summary>
public enum IceBlockerInitialState
{
    /// <summary><c>EIceBlockerState::Complete</c>.</summary>
    Complete = 0,

    /// <summary><c>EIceBlockerState::Damaged</c>.</summary>
    Damaged = 1,

    /// <summary><c>EIceBlockerState::Destroyed</c>.</summary>
    Destroyed = 2,

    /// <summary><c>EIceBlockerState::Resetting</c>.</summary>
    Resetting = 3,
}

/// <summary>World-space oriented box for an ice blocker's collision stage.</summary>
/// <param name="Center">Center of the box in centimetres.</param>
/// <param name="Rotation">World rotation of the box in degrees.</param>
/// <param name="HalfSize">Half extents of the box along its local axes, scaled into world space, in centimetres.</param>
public sealed record IceBlockerBox(Vector3D Center, Rotator Rotation, Vector3D HalfSize);

/// <summary>
/// A placed <c>AIceBlockerActor</c> read from a map's cells: where it stands, its resistance and refreeze tuning,
/// its whole and half collision boxes, and its initial state.
/// </summary>
/// <param name="Cell">World Partition cell package holding the actor.</param>
/// <param name="Actor">The actor's name in the cell.</param>
/// <param name="Location">World location of the actor in centimetres.</param>
/// <param name="BluntResistAmount"><c>AIceBlockerActor.BluntResistAmount</c>, if set.</param>
/// <param name="MeleeResistAmount"><c>AIceBlockerActor.MeleeResistAmount</c>, if set.</param>
/// <param name="FireResistAmount"><c>AIceBlockerActor.FireResistAmount</c>, if set.</param>
/// <param name="RefreezeDelay"><c>AIceBlockerActor.RefreezeDelay</c>, if set.</param>
/// <param name="RefreezeAmount"><c>AIceBlockerActor.RefreezeAmount</c>, if set.</param>
/// <param name="RefreezeInterval"><c>AIceBlockerActor.RefreezeInterval</c>, if set.</param>
/// <param name="FlashFreezeRefreezeDelay"><c>AIceBlockerActor.FlashFreezeRefreezeDelay</c>, if set.</param>
/// <param name="CollisionBoxWhole">World-space <c>CollisionBoxWhole</c> box component, if present.</param>
/// <param name="CollisionBoxHalf">World-space <c>CollisionBoxHalf</c> box component, if present.</param>
/// <param name="CurrentIceBlockerState"><c>AIceBlockerActor.CurrentIceBlockerState</c>, if set.</param>
public sealed record IceBlocker(
    string Cell,
    string Actor,
    Vector3D Location,
    double? BluntResistAmount,
    double? MeleeResistAmount,
    double? FireResistAmount,
    double? RefreezeDelay,
    double? RefreezeAmount,
    double? RefreezeInterval,
    double? FlashFreezeRefreezeDelay,
    IceBlockerBox? CollisionBoxWhole,
    IceBlockerBox? CollisionBoxHalf,
    IceBlockerInitialState? CurrentIceBlockerState);

/// <summary>Script class and member names for <c>AIceBlockerActor</c>.</summary>
public static class IceBlockerClasses
{
    /// <summary>Script class path for <c>AIceBlockerActor</c>.</summary>
    public const string ScriptClass = "/Script/Angelscript.IceBlockerActor";

    /// <summary><c>AIceBlockerActor.RootComponent</c>.</summary>
    public const string RootComponent = "RootComponent";

    /// <summary><c>AIceBlockerActor.CollisionBoxWhole</c>.</summary>
    public const string CollisionBoxWhole = "CollisionBoxWhole";

    /// <summary><c>AIceBlockerActor.CollisionBoxHalf</c>.</summary>
    public const string CollisionBoxHalf = "CollisionBoxHalf";

    /// <summary><c>AIceBlockerActor.RefreezeDelay</c>.</summary>
    public const string RefreezeDelay = "RefreezeDelay";

    /// <summary><c>AIceBlockerActor.FlashFreezeRefreezeDelay</c>.</summary>
    public const string FlashFreezeRefreezeDelay = "FlashFreezeRefreezeDelay";

    /// <summary><c>AIceBlockerActor.RefreezeAmount</c>.</summary>
    public const string RefreezeAmount = "RefreezeAmount";

    /// <summary><c>AIceBlockerActor.RefreezeInterval</c>.</summary>
    public const string RefreezeInterval = "RefreezeInterval";

    /// <summary><c>AIceBlockerActor.BluntResistAmount</c>.</summary>
    public const string BluntResistAmount = "BluntResistAmount";

    /// <summary><c>AIceBlockerActor.FireResistAmount</c>.</summary>
    public const string FireResistAmount = "FireResistAmount";

    /// <summary><c>AIceBlockerActor.MeleeResistAmount</c>.</summary>
    public const string MeleeResistAmount = "MeleeResistAmount";

    /// <summary><c>AIceBlockerActor.CurrentIceBlockerState</c>.</summary>
    public const string CurrentIceBlockerState = "CurrentIceBlockerState";

    /// <summary>The scalar and enum members of <c>AIceBlockerActor</c> read by the extractor.</summary>
    public static IReadOnlyList<string> Members { get; } =
    [
        RefreezeDelay,
        FlashFreezeRefreezeDelay,
        RefreezeAmount,
        RefreezeInterval,
        BluntResistAmount,
        FireResistAmount,
        MeleeResistAmount,
        CurrentIceBlockerState,
    ];
}
