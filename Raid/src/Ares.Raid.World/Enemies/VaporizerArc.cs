using System.Collections.Immutable;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// Runtime access to the verified Vaporizer (<c>C_HeavyDrone_Laser</c>) constants decoded from Arc Raiders Paks.
/// Undecoded native <c>DA_HeavyDroneLaser_AI</c> fields remain explicitly <see langword="null"/> (zero guessed values).
/// </summary>
public static class VaporizerArc
{
    /// <summary>Primary catalog definition from <see cref="VaporizerSnitchOnboardingCatalog"/>.</summary>
    public static VaporizerEnemyDefinition Definition => VaporizerSnitchOnboardingCatalog.Vaporizer;

    /// <summary>Decoded CDO metadata (spawn budget, threat level, nav agent bounds, quest group tags).</summary>
    public static VaporizerCdoSpec Cdo => VaporizerDecodedSpecs.Cdo;

    /// <summary>Decoded <c>HoverMovementComponent1_GEN_VARIABLE</c> parameters and 5-tier speed matrix.</summary>
    public static VaporizerHoverMovementSpec HoverMovement => VaporizerDecodedSpecs.HoverMovement;

    /// <summary>Decoded <c>Tracking Laser</c> ability specification.</summary>
    public static VaporizerLaserAbilitySpec TrackingLaser => VaporizerDecodedSpecs.TrackingLaser;

    /// <summary>Decoded <c>Focused Beams</c> ability specification.</summary>
    public static VaporizerLaserAbilitySpec FocusedBeamLaser => VaporizerDecodedSpecs.FocusedBeamLaser;

    /// <summary>Decoded <c>Dead Eye</c> multi-target laser ability specification.</summary>
    public static VaporizerLaserAbilitySpec DeadEyeLaser => VaporizerDecodedSpecs.DeadEyeLaser;

    /// <summary>Decoded <c>GE_HeavyDrone_LaserDamage</c> effect specification.</summary>
    public static VaporizerEffectSpec LaserDamageEffect => VaporizerDecodedSpecs.LaserDamageEffect;

    /// <summary>Decoded <c>GE_HeavyDrone_LaserDeadEyeDamage</c> effect specification.</summary>
    public static VaporizerEffectSpec DeadEyeDamageEffect => VaporizerDecodedSpecs.DeadEyeDamageEffect;

    /// <summary>Decoded <c>GE_HeavyDrone_LaserFocusBeamDamage</c> effect specification.</summary>
    public static VaporizerEffectSpec FocusBeamDamageEffect => VaporizerDecodedSpecs.FocusBeamDamageEffect;

    /// <summary>Decoded <c>GE_HeavyDrone_LaserAttackCooldown</c> duration in seconds.</summary>
    public static double? AttackCooldownSeconds => VaporizerDecodedSpecs.AttackCooldownEffect.DurationSeconds;

    /// <summary>Decoded <c>DA_Item_Salvage_HeavyDroneLaser_Part</c> metadata.</summary>
    public static VaporizerSalvagePartSpec SalvagePart => VaporizerDecodedSpecs.SalvagePart;

    /// <summary>All 13 decoded <c>SK_HeavyDrone_Laser_01</c> sockets.</summary>
    public static ImmutableArray<VaporizerSocketSpec> Sockets => VaporizerDecodedSpecs.Sockets;

    /// <summary>Whether <c>DA_HeavyDroneLaser_AI</c> has been decoded (currently <see langword="false"/>).</summary>
    public static bool HasDecodedAiTemplate => Definition.AiTemplate is not null;

    /// <summary>Looks up a decoded skeletal socket on <c>SK_HeavyDrone_Laser_01</c> by exact name.</summary>
    public static VaporizerSocketSpec? TryGetSocket(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (VaporizerSocketSpec socket in Sockets)
        {
            if (string.Equals(socket.Name, name, StringComparison.Ordinal))
            {
                return socket;
            }
        }

        return null;
    }

    /// <summary>Looks up a decoded part health rule from <c>DA_Balancing_C_HeavyDrone_Laser</c> by exact query name.</summary>
    public static double? TryGetHealthRule(string queryName)
    {
        ArgumentNullException.ThrowIfNull(queryName);
        foreach (EnemyPartHealthEntry entry in Definition.AttributeData)
        {
            if (string.Equals(entry.QueryName, queryName, StringComparison.Ordinal))
            {
                return entry.Health;
            }
        }

        return null;
    }
}
