using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>
/// A wall of ice that closes a doorway (<c>AIceBlockerActor</c>): raiders shoot, hit or melt it down, and after a while it
/// freezes again.
/// </summary>
/// <param name="Cell">Package of the level that places it.</param>
/// <param name="Actor">Its actor's name in the level.</param>
/// <param name="Location">Where it stands, in world centimetres: the middle of its foot.</param>
/// <param name="Health">Damage it takes until it is gone.</param>
/// <param name="BluntResistance">The share of the damage of bullets it does not take.</param>
/// <param name="MeleeResistance">The share of the damage of melee hits it does not take.</param>
/// <param name="FireResistance">The share of the damage of fire it does not take; below 0 it takes more.</param>
/// <param name="RefreezeDelay">Seconds until it starts to freeze again.</param>
/// <param name="FlashFreezeRefreezeDelay">The same in a flash freeze.</param>
/// <param name="RefreezeAmount">Health it gets back with each step.</param>
/// <param name="RefreezeInterval">Seconds between two steps.</param>
public sealed record IceBlocker(
    string Cell,
    string Actor,
    Vector3D Location,
    double Health,
    double BluntResistance,
    double MeleeResistance,
    double FireResistance,
    double RefreezeDelay,
    double FlashFreezeRefreezeDelay,
    double RefreezeAmount,
    double RefreezeInterval);

/// <summary>What an ice wall does (<c>EIceBlockerState</c>).</summary>
public enum IceBlockerState : byte
{
    /// <summary>Whole.</summary>
    Complete = 0,

    /// <summary>It took damage.</summary>
    Damaged = 1,

    /// <summary>Gone.</summary>
    Destroyed = 2,

    /// <summary>It freezes again.</summary>
    Resetting = 3,
}

/// <summary>What of an ice wall is in the way (<c>ECollisionBlockerType</c>).</summary>
public enum IceBlockerCollision : byte
{
    /// <summary>All of it.</summary>
    Full = 0,

    /// <summary>Its upper part: raiders get through below.</summary>
    Half = 1,

    /// <summary>Nothing.</summary>
    None = 2,
}

/// <summary>What changed the health of an ice wall (<c>EHealthChangeType</c>).</summary>
public enum IceBlockerHealthChange : byte
{
    /// <summary>It froze again.</summary>
    Heal = 0,

    /// <summary>Anything that breaks it.</summary>
    Physical = 1,

    /// <summary>Anything that melts it.</summary>
    Fire = 2,
}

/// <summary>Class and member names of the ice walls, with the values their script class gives them.</summary>
public static class IceBlockerClasses
{
    /// <summary>Class whose replication layout the walls use: their Blueprints add no replicated member.</summary>
    public const string ActorClass = ClassPaths.IceBlockerActor;

    /// <summary>The root component.</summary>
    public const string RootComponent = "RootComponent";

    /// <summary>The component that has the health.</summary>
    public const string HealthComponent = "ActorHealthComponent";

    /// <summary>The box in the way while the wall blocks fully.</summary>
    public const string WholeBox = "CollisionBoxWhole";

    /// <summary>The box at its foot that is in the way with <see cref="WholeBox"/>.</summary>
    public const string PanelBox = "CollisionBoxInteractionPanel";

    /// <summary>The box in the way while the wall blocks half: its upper part.</summary>
    public const string HalfBox = "CollisionBoxHalf";

    /// <summary><c>UActorHealthComponent.MaxHealth</c>.</summary>
    public const string MaxHealth = "MaxHealth";

    /// <summary>Its class default.</summary>
    public const double DefaultMaxHealth = 100;

    /// <summary><c>AIceBlockerActor.BluntResistAmount</c>.</summary>
    public const string BluntResistAmount = "BluntResistAmount";

    /// <summary>Its class default.</summary>
    public const double DefaultBluntResistAmount = 0.75;

    /// <summary><c>AIceBlockerActor.MeleeResistAmount</c>.</summary>
    public const string MeleeResistAmount = "MeleeResistAmount";

    /// <summary>Its class default.</summary>
    public const double DefaultMeleeResistAmount = 0.5;

    /// <summary><c>AIceBlockerActor.FireResistAmount</c>.</summary>
    public const string FireResistAmount = "FireResistAmount";

    /// <summary>Its class default.</summary>
    public const double DefaultFireResistAmount = -0.75;

    /// <summary><c>AIceBlockerActor.RefreezeDelay</c>.</summary>
    public const string RefreezeDelay = "RefreezeDelay";

    /// <summary>Its class default.</summary>
    public const double DefaultRefreezeDelay = 420;

    /// <summary><c>AIceBlockerActor.FlashFreezeRefreezeDelay</c>.</summary>
    public const string FlashFreezeRefreezeDelay = "FlashFreezeRefreezeDelay";

    /// <summary>Its class default.</summary>
    public const double DefaultFlashFreezeRefreezeDelay = 20;

    /// <summary><c>AIceBlockerActor.RefreezeAmount</c>.</summary>
    public const string RefreezeAmount = "RefreezeAmount";

    /// <summary>Its class default.</summary>
    public const double DefaultRefreezeAmount = 0.5;

    /// <summary><c>AIceBlockerActor.RefreezeInterval</c>.</summary>
    public const string RefreezeInterval = "RefreezeInterval";

    /// <summary>Its class default.</summary>
    public const double DefaultRefreezeInterval = 0.25;

    /// <summary><c>AIceBlockerActor.HalfCollisionHealthThreshold</c>, a constant of the class: the share of its health down to which a wall blocks fully.</summary>
    public const double HalfCollisionHealthThreshold = 0.5;

    /// <summary>Packages of the walls' Blueprints.</summary>
    public static IReadOnlyList<string> Blueprints { get; } =
    [
        "/Game/Pioneer/Environment/Nature/Locations/FrozenTrail/Icicles/BP_IceBlockerActor_Gvt_Door",
        "/Game/Pioneer/Environment/Nature/Locations/FrozenTrail/Icicles/BP_IceBlockerActor_Rsr_Door",
        "/Game/Pioneer/Environment/Nature/Locations/FrozenTrail/Icicles/BP_IceBlockerActor_Wrh_Door",
    ];

    /// <summary>The walls' state enum as replication needs it.</summary>
    public static EnumDefinition StateEnum { get; } = new(EnumPaths.EIceBlockerState, 4, Enum.GetNames<IceBlockerState>());

    /// <summary>The enum of what of them is in the way.</summary>
    public static EnumDefinition CollisionEnum { get; } = new(EnumPaths.ECollisionBlockerType, 3, Enum.GetNames<IceBlockerCollision>());

    /// <summary>The enum of what changed their health.</summary>
    public static EnumDefinition HealthChangeEnum { get; } = new(EnumPaths.EHealthChangeType, 3, Enum.GetNames<IceBlockerHealthChange>());
}
