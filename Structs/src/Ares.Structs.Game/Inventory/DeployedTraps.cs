using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Inventory;

/// <summary>What a trap, flag or box that raiders put down does (<see cref="DeployableTrapDefinition"/>).</summary>
public enum TrapKind
{
    /// <summary>It rings while a raider of another squad is near.</summary>
    Noisemaker,

    /// <summary>It fires a flare when its owner says so.</summary>
    RemoteFlare,

    /// <summary>It only stands there.</summary>
    WhiteFlag,

    /// <summary>It gives electric shocks to all that come near.</summary>
    SurgeCoil,

    /// <summary>It launches fireworks when its owner says so.</summary>
    Fireworks,

    /// <summary>It goes off by itself after a while.</summary>
    Deadline,

    /// <summary>A laser sets off the grenade in it.</summary>
    Grenade,

    /// <summary>What is left of another one.</summary>
    Remains,
}

/// <summary>
/// The kinds of traps raiders put down, by the Blueprint class of their actor, with what their script classes and event graphs say.
/// Every one has a root mesh called <see cref="JumpMines.Mesh"/> and, when it can be taken back, an interaction called
/// <see cref="JumpMines.DisarmInteraction"/>.
/// </summary>
public static class DeployedTraps
{
    private static readonly Dictionary<string, TrapKind> s_kinds = new(StringComparer.Ordinal)
    {
        ["/Game/Pioneer/Items/Deployables/SoundTrap/BP_WItem_Deployable_SoundTrap.BP_WItem_Deployable_SoundTrap_C"] = TrapKind.Noisemaker,
        ["/Game/Pioneer/Items/Deployables/RemoteFlareTrap/BP_WItem_Deployable_RemoteFlareTrap.BP_WItem_Deployable_RemoteFlareTrap_C"] = TrapKind.RemoteFlare,
        ["/Game/Pioneer/Items/Deployables/WhiteFlag/BP_WItem_WhiteFlag.BP_WItem_WhiteFlag_C"] = TrapKind.WhiteFlag,
        [ClassPaths.BpWItemEmitterTrapTeslaCoilC] = TrapKind.SurgeCoil,
        ["/Game/Pioneer/Items/Deployables/RemoteTrap_FireworkBox/BP_WItem_RemoteTrap_FireworkBox.BP_WItem_RemoteTrap_FireworkBox_C"] = TrapKind.Fireworks,
        ["/Game/Pioneer/Items/Deployables/TimedMine_Explosive/BP_WItem_TimedMine_Explosive.BP_WItem_TimedMine_Explosive_C"] = TrapKind.Deadline,
        ["/Game/Pioneer/Items/Deployables/LaserTrap_StaminaDoT/BP_WItem_LaserTrap_StaminaDoT.BP_WItem_LaserTrap_StaminaDoT_C"] = TrapKind.Grenade,
        ["/Game/Pioneer/Items/Deployables/LaserTrap_ThrowableDecoy/BP_WItem_LaserTrap_ThrowableDecoy.BP_WItem_LaserTrap_ThrowableDecoy_C"] = TrapKind.Grenade,
        ["/Game/Pioneer/Items/Deployables/LaserTrap_SmokeGrenade/BP_WItem_LaserTrap_SmokeGrenade.BP_WItem_LaserTrap_SmokeGrenade_C"] = TrapKind.Grenade,
        ["/Game/Pioneer/Items/Deployables/LaserTrap_DoTGrenade/BP_WItem_LaserTrap_DoTGrenade.BP_WItem_LaserTrap_DoTGrenade_C"] = TrapKind.Grenade,
    };

    /// <summary>What is left of each kind that leaves something behind, by its Blueprint class.</summary>
    public static IReadOnlyDictionary<TrapKind, string> Remains { get; } = new Dictionary<TrapKind, string>
    {
        [TrapKind.RemoteFlare] = "/Game/Pioneer/Items/Deployables/RemoteFlareTrap/BP_WItem_Deployable_RemoteFlareTrap_Remains.BP_WItem_Deployable_RemoteFlareTrap_Remains_C",
        [TrapKind.SurgeCoil] = "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/BP_WItem_EmitterTrap_TeslaCoil_Remains.BP_WItem_EmitterTrap_TeslaCoil_Remains_C",
        [TrapKind.Fireworks] = "/Game/Pioneer/Items/Deployables/RemoteTrap_FireworkBox/BP_WItem_RemoteTrap_FireworkBox_Remains.BP_WItem_RemoteTrap_FireworkBox_Remains_C",
    };

    /// <summary>What a trap does; null for one no rules are known for.</summary>
    /// <param name="actorClass">Class path of its actor (<see cref="DeployableTrapDefinition.ActorClass"/>).</param>
    /// <returns>The kind.</returns>
    public static TrapKind? KindOf(string actorClass) => s_kinds.TryGetValue(actorClass, out TrapKind kind) ? kind : null;

    /// <summary>The class whose replication layout a kind uses.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The class path.</returns>
    public static string LayoutOf(TrapKind kind) => kind switch
    {
        TrapKind.Noisemaker => ClassPaths.DeployableSoundTrap,
        TrapKind.SurgeCoil => ClassPaths.BpWItemEmitterTrapTeslaCoilC,
        TrapKind.Fireworks => ClassPaths.FireworkBoxWorldItem,
        TrapKind.Deadline => ClassPaths.TimedMineWorldItem,
        TrapKind.Grenade => ClassPaths.LaserTripMineWorldItem,
        _ => ClassPaths.WorldItem,
    };
}

/// <summary>What a Noisemaker does now, as clients know it (<c>ESoundTrapState</c>).</summary>
public enum NoisemakerState : byte
{
    /// <summary>It is off.</summary>
    Disabled = 0,

    /// <summary>It listens.</summary>
    Idle = 1,

    /// <summary>It rings.</summary>
    Alarmed = 2,

    /// <summary>It rang and waits before it listens again.</summary>
    OnCooldown = 3,
}

/// <summary>How a Noisemaker rings (<c>ASoundTrap</c> and its Blueprint).</summary>
public static class Noisemakers
{
    /// <summary>Its state enum as replication needs it.</summary>
    public static EnumDefinition StateEnum { get; } = new(EnumPaths.ESoundTrapState, 4, Enum.GetNames<NoisemakerState>());

    /// <summary>Seconds between two looks around (<c>TickInterval</c>).</summary>
    public const double LookInterval = 0.25;

    /// <summary>Seconds it goes on ringing after nobody is near any more (<c>DeactivationDelay</c>).</summary>
    public const double RingsOn = 4;

    /// <summary>Seconds between two noises ARCs hear while it rings.</summary>
    public const double NoiseInterval = 0.5;

    /// <summary>Where it looks from, relative to it, in centimetres.</summary>
    public const double EyeHeight = 24.75;
}

/// <summary>How a Remote Raider Flare is fired (the event graph of its Blueprint).</summary>
public static class RemoteFlares
{
    /// <summary>Seconds from the use of the remote until the launcher shows.</summary>
    public const double Delay = 0.5;

    /// <summary>How far above it the launcher shows, in centimetres.</summary>
    public const double LauncherHeight = 100;

    /// <summary>The flare's <c>TotalTime</c> in seconds, a little longer than a downed raider's.</summary>
    public const double TotalTime = 40;
}

/// <summary>How a Surge Coil gives shocks (<c>ATeslaCoilWorldItem</c> and its Blueprint).</summary>
public static class SurgeCoils
{
    /// <summary>Seconds until it gives the first one (<c>ArmingTime</c>).</summary>
    public const double ArmDelay = 3;

    /// <summary>Seconds between two (<c>EffectApplicationInterval</c>).</summary>
    public const double Interval = 0.5;

    /// <summary>How far it reaches, in centimetres (<c>ProximityRadius</c>).</summary>
    public const double Reach = 1000;

    /// <summary>How far above it a shock starts, in centimetres (<c>ZapFromZOffset</c>).</summary>
    public const double ZapHeight = 40;

    /// <summary>What a shock costs itself of its health (<c>SelfDamagePerZap</c>).</summary>
    public const double Wear = 1;

    /// <summary>How far beyond its reach the place of a shock can be told, in centimetres.</summary>
    public const double PlaceMargin = 250;

    /// <summary>Seconds from the end of its health until its remains take its place.</summary>
    public const double BreakDelay = 0.1;

    /// <summary>Seconds it takes to fold after it was disarmed.</summary>
    public const double FoldDelay = 0.55;
}

/// <summary>How a Fireworks Box works (<c>AFireworkBoxWorldItem</c> and its Blueprint).</summary>
public static class FireworksBoxes
{
    /// <summary>How many rockets it launches (<c>RocketsToFire</c>).</summary>
    public const int Rockets = 12;

    /// <summary>The longest it waits for the first one, in seconds (<c>FirstRocketDelay</c>).</summary>
    public const double LongestStart = 0.5;

    /// <summary>Seconds between two rockets (<c>DelayBetweenRockets</c>).</summary>
    public const double Interval = 0.5;

    /// <summary>The longest it takes to blow up once it is broken, in seconds (<c>DestroyOnDamageDelay</c>).</summary>
    public const double LongestBreakDelay = 1;
}

/// <summary>How a Deadline goes off (the event graph of its Blueprint).</summary>
public static class Deadlines
{
    /// <summary>Seconds until it goes off.</summary>
    public const double Fuse = 7.7;

    /// <summary>How far above it the explosion is, in centimetres.</summary>
    public const double BlastHeight = 10;

    /// <summary>Seconds from then until it is gone, and its wave reaches the raiders around it.</summary>
    public const double GoneAfter = 0.2;

    /// <summary>How far the wave reaches, in centimetres.</summary>
    public const double WaveReach = 1800;

    /// <summary>How hard the wave pushes.</summary>
    public const ForceMagnitude WaveForce = ForceMagnitude.Medium;
}

/// <summary>How the laser of a grenade trap works (<c>ALaserTripMineWorldItem</c> and its Blueprint).</summary>
public static class GrenadeTraps
{
    /// <summary>Seconds until the laser is on (<c>ArmingTime</c>).</summary>
    public const double ArmDelay = 1;

    /// <summary>The longest its laser is, in centimetres (<c>MaxLaserLength</c>).</summary>
    public const double Reach = 500;

    /// <summary>Where the laser starts above it, in centimetres (<c>LaserStartOffset</c>).</summary>
    public const double LaserHeight = 20.06;

    /// <summary>How much shorter the laser has to become to set it off, in centimetres (<c>LengthTolerance</c>).</summary>
    public const double Tolerance = 5;

    /// <summary>Seconds from then until it is gone.</summary>
    public const double GoneAfter = 0.2;
}
