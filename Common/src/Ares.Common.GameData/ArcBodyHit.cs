using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;

namespace Ares.Common.GameData;

/// <summary>
/// What a walking ARC does to a player its body or a leg runs into (a <c>UConstructableCollisionGameplayEffectApplicatorComponent</c>):
/// it hurts and pushes them, more the faster that part moves, and nothing of the kind hits them again for a moment. Speeds
/// are in centimetres per second.
/// </summary>
/// <param name="Damage">The damage at full speed; 0 for one that only pushes.</param>
/// <param name="Shares">The share of it by the speed of the part (<c>VelocityToDamageCurve</c>).</param>
/// <param name="ImmuneSeconds">How long no walking ARC's body hits the player again.</param>
/// <param name="PushSpeed">The part pushes from this speed on (<c>MinKnockbackVelocity</c>).</param>
/// <param name="Push">How hard it does (<c>MinKnockbackMagnitude</c>).</param>
/// <param name="HardPushSpeed">It pushes harder from this speed on (<c>MaxKnockbackVelocity</c>).</param>
/// <param name="HardPush">How hard it does then (<c>MaxKnockbackMagnitude</c>).</param>
/// <param name="Shapes">The shapes of the parts that hit.</param>
public sealed record ArcBodyHit(
    ArcAttackDamage Damage,
    IReadOnlyList<FloatCurveKey> Shares,
    double ImmuneSeconds,
    double PushSpeed,
    ForceMagnitude Push,
    double HardPushSpeed,
    ForceMagnitude HardPush,
    IReadOnlyList<ArcBodyShape> Shapes)
{
    /// <summary>The share of its damage a part deals at a speed.</summary>
    /// <param name="speed">The speed.</param>
    /// <returns>The share, 0 to 1.</returns>
    public double Share(double speed) => Math.Clamp(FloatCurve.Evaluate(Shares, speed, 0), 0, 1);

    /// <summary>How hard a part pushes at a speed.</summary>
    /// <param name="speed">The speed.</param>
    /// <returns>The force class; <see cref="ForceMagnitude.None"/> for a part too slow.</returns>
    public ForceMagnitude PushAt(double speed) => speed < PushSpeed ? ForceMagnitude.None : speed < HardPushSpeed ? Push : HardPush;
}

/// <summary>A convex shape of a part of a walking ARC, which moves with one of its bodies.</summary>
/// <param name="PartId">The part.</param>
/// <param name="BodyPartId">The part whose body it moves with, which is itself or one it sits on.</param>
/// <param name="Points">Its corners in that body's space, in centimetres.</param>
public sealed record ArcBodyShape(int PartId, int BodyPartId, IReadOnlyList<Vector3D> Points);

/// <summary>Points on the surface of a part of a walking ARC, which move with one of its bodies.</summary>
/// <param name="PartId">The part.</param>
/// <param name="BodyPartId">The part whose body they move with, which is itself or one it sits on.</param>
/// <param name="Points">The points in that body's space, in centimetres.</param>
public sealed record ArcSurfacePoints(int PartId, int BodyPartId, IReadOnlyList<Vector3D> Points);

/// <summary>The class defaults of the script with which walking ARCs hit players they run into, which an ARC takes where its cooked objects set none.</summary>
public static class ArcBodyHitDefaults
{
    /// <summary><c>MinKnockbackVelocity</c>, in centimetres per second.</summary>
    public const double PushSpeed = 1000;

    /// <summary><c>MinKnockbackMagnitude</c>.</summary>
    public const ForceMagnitude Push = ForceMagnitude.Small;

    /// <summary><c>MaxKnockbackVelocity</c>, in centimetres per second.</summary>
    public const double HardPushSpeed = 800;

    /// <summary><c>MaxKnockbackMagnitude</c>.</summary>
    public const ForceMagnitude HardPush = ForceMagnitude.Medium;

    /// <summary>The keys of <c>VelocityToDamageCurve</c>.</summary>
    public static IReadOnlyList<FloatCurveKey> Shares { get; } = [new(0, 0, CurveInterpolation.Linear, 0, 0), new(2000, 1, CurveInterpolation.Linear, 0, 0)];
}
