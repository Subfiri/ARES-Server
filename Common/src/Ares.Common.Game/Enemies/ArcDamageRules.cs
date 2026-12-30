using System.Collections.Frozen;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Enemies;

/// <summary>
/// A resistance group's resistances: the share of damage a part of the group ignores (negative values add damage). The
/// explosive resistance follows from the physical one (see <see cref="ArcDamageRules.Resistance"/>).
/// </summary>
/// <param name="Physical">Against physical damage.</param>
/// <param name="Fire">Against fire.</param>
/// <param name="Electric">Against electricity.</param>
/// <param name="Melee">Against melee hits.</param>
public sealed record ArcResistances(double Physical, double Fire, double Electric, double Melee);

/// <summary>Shares of the damage a part takes that it passes on to the frame and to its parent part.</summary>
/// <param name="Frame">Share passed to the frame.</param>
/// <param name="Parent">Share passed to the parent part.</param>
public sealed record ArcPropagation(double Frame, double Parent);

/// <summary>What an ARC does with damage beyond its parts: collisions and the self-destruct timers.</summary>
/// <param name="CollisionDamage">Damage the frame takes from a collision of each class; a class absent here does no damage.</param>
/// <param name="StuckSelfDestructSeconds">How long a broken ARC stays stuck on the ground before it destroys itself.</param>
/// <param name="UpsideDownSelfDestructSeconds">How long an ARC stays upside down before it destroys itself.</param>
public sealed record ArcDamageProfile(
    FrozenDictionary<ArcCollisionType, double> CollisionDamage,
    double StuckSelfDestructSeconds,
    double UpsideDownSelfDestructSeconds);

/// <summary>
/// The damage rules the game data does not hold: resistances and propagation by resistance group, the explosive resistance
/// curve, the severity cut-off and the falloff cap, loaded from <c>arc-damage.json</c>. What differs between ARCs is in each
/// one's <see cref="ArcDamageProfile"/>.
/// </summary>
/// <param name="Resistances">Resistances by resistance group; a group absent here resists nothing.</param>
/// <param name="Propagation">How each resistance group passes damage on; a group absent here passes nothing.</param>
/// <param name="PreferParentPropagation">How a part that prefers its parent passes damage on (armor excepted).</param>
/// <param name="ExplosiveFactor">Factor of the physical resistance in the explosive resistance.</param>
/// <param name="ExplosiveScale">Scale of the explosive resistance's complement.</param>
/// <param name="IneffectiveShare">A hit whose damage after resistance is at most this share of the raw damage is ineffective.</param>
/// <param name="MaxFalloff">Highest damage falloff multiplier a firearm's curve can give.</param>
/// <param name="LargeArcBlastShare">
/// Share of a launcher round's damage the frame of an ARC larger than the blast takes when it is not known which part the
/// round hit. The game damages only the parts in the blast's reach, each by its distance; this estimate stands for them.
/// </param>
/// <param name="MeleeFrameShare">
/// Share of a melee hit's damage the ARC's frame takes. The game damages the part the weapon struck; this estimate stands
/// for it.
/// </param>
public sealed record ArcDamageRules(
    FrozenDictionary<ArcResistanceGroup, ArcResistances> Resistances,
    FrozenDictionary<ArcResistanceGroup, ArcPropagation> Propagation,
    ArcPropagation PreferParentPropagation,
    double ExplosiveFactor,
    double ExplosiveScale,
    double IneffectiveShare,
    double MaxFalloff,
    double LargeArcBlastShare,
    double MeleeFrameShare)
{
    private static readonly ArcResistances s_none = new(0, 0, 0, 0);
    private static readonly ArcPropagation s_nothing = new(0, 0);

    /// <summary>
    /// The resistance of a part of <paramref name="group"/> to <paramref name="type"/>. Explosive resistance is
    /// <c>1 - (1 - physical × ExplosiveFactor) × ExplosiveScale</c>. Armor-bypass damage meets no resistance; armor-only
    /// damage wears only a player's shield, so an ARC part resists all of it.
    /// </summary>
    public double Resistance(ArcResistanceGroup group, ArcDamageType type)
    {
        ArcResistances resistances = Resistances.GetValueOrDefault(group, s_none);
        return type switch
        {
            ArcDamageType.Blunt => resistances.Physical,
            ArcDamageType.Explosive => 1 - ((1 - (resistances.Physical * ExplosiveFactor)) * ExplosiveScale),
            ArcDamageType.Thermal => resistances.Fire,
            ArcDamageType.Shock => resistances.Electric,
            ArcDamageType.Melee => resistances.Melee,
            ArcDamageType.ArmorBypass => 0,
            ArcDamageType.ArmorOnly => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No resistance applies to this damage type"),
        };
    }

    /// <summary>How a part of <paramref name="group"/> passes damage on, before its place in the part tree.</summary>
    /// <param name="group">The part's resistance group.</param>
    /// <param name="preferParent">Whether the part prefers its parent.</param>
    public ArcPropagation PropagationOf(ArcResistanceGroup group, bool preferParent) =>
        preferParent && group != ArcResistanceGroup.Armor ? PreferParentPropagation : Propagation.GetValueOrDefault(group, s_nothing);
}
