namespace Ares.Structs.Game.Inventory;

/// <summary>The Showstopper, the grenade that stuns. Besides its fuse, a foe close to it sets it off.</summary>
public static class Showstopper
{
    /// <summary>The Showstopper's item, by technical name.</summary>
    public const string TechnicalName = "DA_Item_StunGrenade";

    /// <summary>
    /// How near an ARC or a raider of another squad sets it off, from its middle, in centimetres (<c>SphereComponent_Proximity</c>,
    /// whose targets are <c>TeamHostile</c>).
    /// </summary>
    public const double ProximityRadius = 150;
}
