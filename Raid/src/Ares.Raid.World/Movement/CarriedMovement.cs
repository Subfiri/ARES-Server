namespace Ares.Raid.World.Movement;

/// <summary>What an object in a character's hands keeps it from.</summary>
public enum CarriedObject : byte
{
    /// <summary>Empty hands.</summary>
    None = 0,

    /// <summary>The character walks and neither rolls, jumps nor vaults.</summary>
    Held = 1,

    /// <summary>The character walks and does not roll; its skill lets it jump and vault.</summary>
    HeldVaulting = 2,
}

/// <summary>What a carried load does to its character's movement.</summary>
/// <param name="Load">The load's class.</param>
/// <param name="SpeedMultiplier">What the heavy effect multiplies <c>MaxSpeedModifier</c> by; 1 below the carrying limit.</param>
public readonly record struct CarriedMovement(CarriedLoad Load, float SpeedMultiplier)
{
    /// <summary>Whether an ARC holds on to the character, whose slow replaces the load's slowdown.</summary>
    public bool Grabbed { get; init; }

    /// <summary>The object in the character's hands.</summary>
    public CarriedObject Object { get; init; }

    /// <summary>Whether gas the character breathed keeps it from sprinting.</summary>
    public bool Gassed { get; init; }

    /// <summary>A load below the carrying limit: it changes nothing.</summary>
    public static CarriedMovement None { get; } = new(CarriedLoad.Normal, 1);

    /// <summary>
    /// The effect of a carried weight: from the carrying limit on the load is heavy and takes the whole slowdown, however
    /// far above the limit the weight is.
    /// </summary>
    /// <param name="weight">The <c>Weight</c> attribute.</param>
    /// <param name="maximum">The <c>MaxWeight</c> attribute.</param>
    /// <param name="slowdownPercent">Speed lost from the carrying limit on, in percent.</param>
    /// <returns>The effect.</returns>
    public static CarriedMovement Of(float weight, float maximum, int slowdownPercent)
    {
        CarriedLoad load = MovementModifiers.Classify(weight, maximum);
        if (load == CarriedLoad.Normal)
        {
            return None;
        }

        int clampedPercent = Math.Clamp(slowdownPercent, 0, 100);
        return new CarriedMovement(load, (float)(1 - (clampedPercent / 100.0)));
    }

    /// <summary>The movement input of a character with this load.</summary>
    /// <param name="electrified">Whether an electric shock slows the character, which replaces every other slowdown.</param>
    /// <returns>The input.</returns>
    public MovementModifierInput Input(bool electrified) => new(
        electrified ? MovementModifiers.ElectrifiedAttributes
            : Grabbed ? MovementModifiers.GrabbedAttributes
            : SpeedAttributes.Default.WithMaxSpeedMultiplier(SpeedMultiplier),
        Heavy: Load != CarriedLoad.Normal, SuperHeavy: Load == CarriedLoad.SuperHeavy, ForcedWalk: Object != CarriedObject.None,
        SlowedByCarryable: Object != CarriedObject.None)
    {
        RollBlocked = Object != CarriedObject.None,
        RamBlocked = Object != CarriedObject.None,
        JumpsBlocked = Object == CarriedObject.Held,
        SprintBlocked = Gassed,
    };
}
