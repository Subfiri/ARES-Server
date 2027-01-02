using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Inventory;

/// <summary>A throwable whose thrown actor is of a class of its own, unlike a plain grenade (<c>AGrenadeWorldItem</c>).</summary>
/// <param name="TechnicalName">Its item, by technical name.</param>
/// <param name="ActorClass">Class whose replication layout the thrown actor uses.</param>
/// <param name="EndCall">The call that makes clients show how it goes off; null for one that only goes away, such as one that turns into a cloud.</param>
public sealed record ThrownItem(string TechnicalName, string ActorClass, string? EndCall)
{
    /// <summary>Seconds from what it touches first until it goes off, 0 for at once; null for one with a fuse that starts with the throw.</summary>
    public double? SecondsFromTouch { get; init; }

    /// <summary>The call that tells clients that this time started; null for none.</summary>
    public string? TouchCall { get; init; }

    /// <summary>The call that tells clients that it is about to send its missile, at an ARC it found or after <see cref="SecondsToCall"/>; null for one without that.</summary>
    public string? FoundCall { get; init; }

    /// <summary>Seconds from the throw until <see cref="FoundCall"/>, for one that looks for no ARC; null for any other.</summary>
    public double? SecondsToCall { get; init; }

    /// <summary>Class whose replication layout its missile uses, for one that knows no target and explodes on whatever it hits; null for missiles that fly at ARCs.</summary>
    public string? MissileClass { get; init; }

    /// <summary>The call that tells clients that it found none and gives up; null for one that looks for none.</summary>
    public string? GaveUpCall { get; init; }

    /// <summary>What its <see cref="EndCall"/> names as the reason (<c>EWorldItemTriggerTypes</c>); null for a call that names none.</summary>
    public ulong? EndReason { get; init; }

    /// <summary>The noise its class makes as it goes off, by the tag ARCs hear it with; null for one that its <see cref="ThrowableDefinition"/> tells.</summary>
    public string? Noise { get; init; }
}

/// <summary>The throwables whose thrown actors are of classes of their own. The rest is in their <see cref="ThrowableDefinition"/>.</summary>
public static class ThrownItems
{
    /// <summary>The Gas Grenade: it turns into a cloud of gas where it hits.</summary>
    public static ThrownItem GasGrenade { get; } = new("DA_Item_Throwable_StaminaDoTGrenade", ClassPaths.GasEffectGrenadeWorldItem, null)
    {
        SecondsFromTouch = 0,
        Noise = GameNames.DetonationTags.Air,
    };

    /// <summary>The Smoke Grenade: it turns into a cloud of smoke where it hits.</summary>
    public static ThrownItem Smoke { get; } = GasGrenade with { TechnicalName = "DA_Item_SmokeGrenade" };

    /// <summary>The Li'l Smoke Grenade: as the Smoke Grenade, with a smaller cloud.</summary>
    public static ThrownItem SmallSmoke { get; } = GasGrenade with { TechnicalName = "DA_Item_Throwable_SmokeGrenade_Small" };

    /// <summary>The Blaze Grenade: it sets fire to where it hits, and is gone.</summary>
    public static ThrownItem Blaze { get; } = new("DA_Item_DoTGrenade", ClassPaths.WorldItem, null) { SecondsFromTouch = 0 };

    /// <summary>
    /// The Snap Blast Grenade: it sticks to what it hits first, an ARC or a raider of another squad too, and goes off three seconds later
    /// (<c>AStickyGrenade.DetonationDelay</c>).
    /// </summary>
    public static ThrownItem SnapBlast { get; } = new("DA_Item_BasicStickyGrenade", ClassPaths.StickyGrenade, FunctionNames.MulticastUnderscoreDetonate)
    {
        SecondsFromTouch = 3,
        TouchCall = FunctionNames.MulticastStartCountdown,
    };

    /// <summary>The Shrapnel Grenade, whose fuse starts with the throw.</summary>
    public static ThrownItem Shrapnel { get; } = new("DA_Item_Throwable_ShrapnelGrenade", ClassPaths.ShrapnelGrenadeWorldItem, FunctionNames.MulticastUnderscoreDetonate);

    /// <summary>The Lure Grenade, which sticks to what it hits first, calls ARCs and ends by itself (<see cref="LureGrenades"/>).</summary>
    public static ThrownItem Lure { get; } = new("DA_Item_ThrowableDecoy", ClassPaths.WorldItem, null);

    /// <summary>The Seeker Grenade, which sends a missile at an ARC near it and is gone after that, or after it found none.</summary>
    public static ThrownItem Seeker { get; } = new("DA_Item_HomingMissileGrenade", ClassPaths.BpWItemHomingMissileGrenadeC, null)
    {
        FoundCall = FunctionNames.MulticastPlayTargetFoundEffect,
        GaveUpCall = FunctionNames.MulticastPlayTimeOutEffect,
    };

    /// <summary>The Wolfpack, which bursts into missiles for the ARCs around it. Its fuse starts with the throw (<c>Start</c>), and clients show the burst for that.</summary>
    public static ThrownItem Wolfpack { get; } = new("DA_Item_ScatterMissileGrenade", ClassPaths.WorldItem, FunctionNames.MulticastDestroyReason) { EndReason = 0 };

    /// <summary>The Comet Igniter, which sends a missile straight down.</summary>
    public static ThrownItem CometIgniter { get; } = new("DA_Item_Salvage_CometPart", ClassPaths.BpWItemCometPartC, null)
    {
        FoundCall = FunctionNames.MulticastPlayTargetFoundEffect,
        SecondsToCall = 0.6,
        MissileClass = ClassPaths.BpWItemCometPartMissileC,
    };

    private static readonly ThrownItem[] s_all = [GasGrenade, Smoke, SmallSmoke, Blaze, SnapBlast, Shrapnel, Lure, Seeker, Wolfpack, CometIgniter];

    /// <summary>The class and the end of a throwable.</summary>
    /// <param name="technicalName">Its item, by technical name.</param>
    /// <returns>Those, or null for a throwable that is a plain grenade or is not known.</returns>
    public static ThrownItem? Of(string technicalName) => s_all.FirstOrDefault(item => item.TechnicalName.Equals(technicalName, StringComparison.Ordinal));
}
