namespace Ares.Structs.Game.Characters;

/// <summary>An effect that burns its target: the thermal damage each of its executions deals.</summary>
/// <param name="Definition">The effect.</param>
/// <param name="Damage">Thermal damage of one execution.</param>
public sealed record BurningEffect(GameplayEffectDefinition Definition, double Damage);

/// <summary>
/// The effects that burn a raider or an ARC, as their classes define them. Each executes every tenth of a second, first one period
/// after it is applied, and grants <see cref="GameNames.BurningTags.Burning"/>.
/// </summary>
public static class BurningEffects
{
    /// <summary>The burn of a Firefly's flame; it runs out shortly after the flame's last hit.</summary>
    public static BurningEffect FireflyFlame { get; } = Burn(GameNames.BurningEffects.FireflyFlame, 0.6, 0.45);

    /// <summary>The common burn: fire on the ground.</summary>
    public static BurningEffect Fire { get; } = Burn(GameNames.BurningEffects.Fire, 1.5, 1.125);

    /// <summary>The burn of everyone near a charging Bully.</summary>
    public static BurningEffect BullyCharge { get; } = Burn(GameNames.BurningEffects.BullyCharge, 1.5, 1.125);

    /// <summary>The burn of incendiary rounds, on raiders and ARCs alike.</summary>
    public static BurningEffect IncendiaryRounds { get; } = Burn(GameNames.BurningEffects.IncendiaryRounds, 2, 0.5);

    /// <summary>The burn of ground a Queen's laser scorched.</summary>
    public static BurningEffect LaserScorch { get; } = Burn(GameNames.BurningEffects.LaserScorch, 1.5, 4.5);

    /// <summary>The burn of ground a Vaporizer's laser scorched.</summary>
    public static BurningEffect VaporizerScorch { get; } = Burn(GameNames.BurningEffects.VaporizerScorch, 1.5, 0.75);

    /// <summary>The burn of a closed room, which lasts until it is removed.</summary>
    public static BurningEffect ExploitArea { get; } = Burn(GameNames.BurningEffects.ExploitArea, null, 3);

    /// <summary>The burn of a Harvester's core that vents, which lasts until it is removed. Only raids with a Harvester have it.</summary>
    public static BurningEffect HarvesterVenting { get; } = Burn(GameNames.BurningEffects.HarvesterVenting, null, 1.5);

    /// <summary>The burning effects every raid can have.</summary>
    public static IReadOnlyList<BurningEffect> All { get; } = [FireflyFlame, Fire, BullyCharge, IncendiaryRounds, LaserScorch, ExploitArea, VaporizerScorch];

    private static BurningEffect Burn(string effectClass, double? seconds, double damage) => new(
        new GameplayEffectDefinition(effectClass, seconds is null ? GameplayEffectDurationPolicy.Infinite : GameplayEffectDurationPolicy.HasDuration, seconds, 0.1, false,
            GameplayPeriodInhibitionPolicy.NeverReset, [], [], [GameNames.BurningTags.Burning], [], [], []),
        damage);
}
