using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Inventory;

/// <summary>
/// The values a firearm fires and reloads with: its class's authored values with the modifiers of its quality level, of
/// the upgrades built into it and of its installed mods (see <see cref="WeaponModifierSum"/>).
/// </summary>
public sealed class FirearmStats
{
    private readonly WeaponModifierSum _modifiers;

    private FirearmStats(FirearmDefinition firearm, int quality, WeaponModifierSum modifiers)
    {
        _modifiers = modifiers;
        Firearm = firearm;
        Quality = quality;
        ClipSize = RoundUp(WeaponStat.ClipSize, firearm.ClipSize);
        FireRate = modifiers.Apply(WeaponStat.FireRate, firearm.FireRate);
        ReloadSeconds = modifiers.Apply(WeaponStat.ReloadTime, firearm.BaseReloadSeconds);
        CooldownSeconds = modifiers.Apply(WeaponStat.CooldownTime, firearm.CooldownSeconds);
        BurnRate = modifiers.Apply(WeaponStat.BurnRate, firearm.BurnRate);
        BurstSize = RoundUp(WeaponStat.BurstSize, firearm.BurstSize);
        FiringMode = modifiers.FiringMode ?? firearm.FiringMode;
        BlocksSprint = modifiers.BlocksSprint ?? firearm.BlocksSprint;
        LoadedRounds = firearm.LoopingReload is { } looping
            ? Math.Max(1, checked((int)Math.Round(modifiers.Apply(WeaponStat.LoopingReloadAmount, looping.BaseAmount), MidpointRounding.AwayFromZero)))
            : ClipSize;
        double zoomSpeed = modifiers.Apply(WeaponStat.ZoomSpeed, firearm.ZoomSeconds);
        ZoomSeconds = firearm.ZoomSeconds > 0 && zoomSpeed > 0 ? firearm.ZoomSeconds * firearm.ZoomSeconds / zoomSpeed : 0;
        LaunchSpeed = modifiers.Apply(WeaponStat.LaunchSpeed, firearm.Projectile?.Launched?.Speed ?? 0);
        TaggingSeconds = modifiers.Apply(WeaponStat.TaggingTime, firearm.Projectile?.TaggingSeconds ?? 0);
        Damage = new ShotDamage(firearm.Damage with
        {
            Physical = modifiers.Apply(WeaponStat.PhysicalDamage, firearm.Damage.Physical),
            CriticalMultiplier = modifiers.Apply(WeaponStat.CriticalDamageMultiplier, firearm.Damage.CriticalMultiplier),
            AiWeakSpotMultiplier = modifiers.Apply(WeaponStat.AiWeakSpotDamageMultiplier, firearm.Damage.AiWeakSpotMultiplier),
        }, modifiers);
        return;

        int RoundUp(WeaponStat stat, double authored) => checked((int)Math.Ceiling(modifiers.Apply(stat, authored)));
    }

    /// <summary>The firearm class's authored values.</summary>
    public FirearmDefinition Firearm { get; }

    /// <summary>The gun's quality level, from 0.</summary>
    public int Quality { get; }

    /// <summary>Rounds the magazine holds.</summary>
    public int ClipSize { get; }

    /// <summary>Shots per minute.</summary>
    public double FireRate { get; }

    /// <summary>The full reload time, in seconds.</summary>
    public double ReloadSeconds { get; }

    /// <summary>The wait after a burst or bolt cycle, in seconds.</summary>
    public double CooldownSeconds { get; }

    /// <summary>Durability a shot takes, 0 to 1.</summary>
    public double BurnRate { get; }

    /// <summary>Shots of a burst.</summary>
    public int BurstSize { get; }

    /// <summary>How the trigger fires.</summary>
    public FiringMode FiringMode { get; }

    /// <summary>Whether firing keeps the shooter from sprinting.</summary>
    public bool BlocksSprint { get; }

    /// <summary>Rounds one load of the reload puts in the magazine: a few for a round-by-round reload, else the whole magazine.</summary>
    public int LoadedRounds { get; }

    /// <summary>Time to aim down the sights, in seconds.</summary>
    public double ZoomSeconds { get; }

    /// <summary>Speed a launcher fires its projectile with, in cm/s; 0 for a gun that fires bullets.</summary>
    public double LaunchSpeed { get; }

    /// <summary>Time a hit marks its target, in seconds; 0 for a gun that marks none.</summary>
    public double TaggingSeconds { get; }

    /// <summary>What one projectile does to what it hits.</summary>
    public ShotDamage Damage { get; }

    /// <summary>What a shot is louder for ARCs than its firearm's own loudness, in decibels.</summary>
    public double AiNoise => _modifiers.AiNoise;

    /// <summary>The values of a firearm.</summary>
    /// <param name="firearm">The firearm class's authored values.</param>
    /// <param name="quality">Its quality level, from 0; a level the class has no modifiers for changes nothing.</param>
    /// <param name="mods">The installed mods; none for a bare firearm.</param>
    /// <returns>The firearm's values.</returns>
    public static FirearmStats Of(FirearmDefinition firearm, int quality, IReadOnlyCollection<WeaponModDefinition> mods)
    {
        ArgumentNullException.ThrowIfNull(firearm);
        ArgumentNullException.ThrowIfNull(mods);
        if (mods.Any(mod => mod is null))
        {
            throw new ArgumentException("Installed mods must not contain null entries.", nameof(mods));
        }

        IEnumerable<WeaponModifiers> level = quality >= 0 && quality < firearm.Qualities.Count ? [firearm.Qualities[quality]] : [];
        return new FirearmStats(firearm, quality, new WeaponModifierSum([.. level, .. firearm.Upgrades, .. mods.Select(mod => mod.Modifiers)]));
    }

    /// <summary>A stat with the gun's modifiers, for the stats of its spread and recoil, whose authored values change as it fires and moves.</summary>
    /// <param name="stat">The stat.</param>
    /// <param name="authored">Its value without them.</param>
    /// <returns>Its value with them.</returns>
    public double Apply(WeaponStat stat, double authored) => _modifiers.Apply(stat, authored);

    /// <summary>The time to draw the gun, in seconds.</summary>
    /// <param name="authored">The item's own time.</param>
    /// <returns>Its time with the gun's modifiers.</returns>
    public double EquipSeconds(double authored) => _modifiers.Apply(WeaponStat.EquipTime, authored);

    /// <summary>The time to holster the gun, in seconds.</summary>
    /// <param name="authored">The item's own time.</param>
    /// <returns>Its time with the gun's modifiers.</returns>
    public double UnequipSeconds(double authored) => _modifiers.Apply(WeaponStat.UnequipTime, authored);
}
