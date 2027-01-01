namespace Ares.Structs.Game.Inventory;

/// <summary>How a Lure Grenade is once it was thrown (the class <c>BP_WItem_ThrowableDecoy</c> and its components).</summary>
public static class LureGrenades
{
    /// <summary>The damage it takes until it is broken. Whose does not matter, its thrower's too.</summary>
    public const double Health = 30;

    /// <summary>How near ARCs take it for a target, in centimetres (<c>ThreatRange</c>).</summary>
    public const double Reach = 5000;

    /// <summary>Seconds between two of its calls, which ARCs hear as <see cref="GameNames.DetonationTags.Lure"/>. The first comes at once.</summary>
    public const double CallInterval = 1;
}
