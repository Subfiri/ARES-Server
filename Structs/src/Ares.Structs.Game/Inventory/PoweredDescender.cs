namespace Ares.Structs.Game.Inventory;

/// <summary>
/// What a Powered Descender does to a falling character and to itself while it is used (<c>UPoweredDescenderGadgetItem</c>).
/// Its thrust stays below the fall acceleration: it keeps a fall from getting faster and lifts nobody. On the ground it
/// pushes nothing.
/// </summary>
/// <param name="UpwardsAcceleration">Upward acceleration at the start of the use, in world units per second squared (<c>BaseUpwardsVelocity</c>).</param>
/// <param name="MaxUpwardsAcceleration">The most upward acceleration (<c>MaxUpwardsVelocity</c>).</param>
/// <param name="UpwardsAccelerationPerSecond">What each second of the use adds to it in a fast fall (<c>UpwardsVelocityIncrement</c>).</param>
/// <param name="SlowFallVelocity">Vertical velocity from which on down a second adds all of that (<c>SlowRampVelocityThreshold</c>).</param>
/// <param name="SlowFallShare">The share it adds to a character that does not fall (<c>SlowRampMultiplier</c>).</param>
/// <param name="SidewaysAcceleration">Horizontal acceleration at full movement input (<c>SidewaysVelocityIncrement</c>).</param>
/// <param name="WearPerSecond">Durability it loses a second while it is used, of 1 (<c>DurabilityConsumedPerSecondWhileUsed</c>).</param>
public sealed record PoweredDescender(
    double UpwardsAcceleration,
    double MaxUpwardsAcceleration,
    double UpwardsAccelerationPerSecond,
    double SlowFallVelocity,
    double SlowFallShare,
    double SidewaysAcceleration,
    double WearPerSecond)
{
    /// <summary>Name of the item's script class.</summary>
    public const string ScriptClass = "UPoweredDescenderGadgetItem";

    /// <summary>What the script class sets for an item that stores none of the members; the wear is the item's own.</summary>
    public static PoweredDescender Default { get; } = new(1500, 1925, 250, -50, 0.1, 500, 0);
}
