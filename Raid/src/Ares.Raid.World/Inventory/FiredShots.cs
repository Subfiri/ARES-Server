using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// One shot of a player's gun: what its projectiles do when they land, which may be after the gun left the player's hands.
/// </summary>
/// <param name="Number">The gun's shot counter once the shot was fired.</param>
/// <param name="Firearm">The gun's technical name.</param>
/// <param name="Stats">The values the gun fired with.</param>
/// <param name="Damage">What each projectile does, with the charge the shot was fired with.</param>
/// <param name="Gun">Inventory identity of the gun.</param>
public sealed record FiredShot(int Number, string Firearm, FirearmStats Stats, ShotDamage Damage, Guid Gun)
{
    /// <summary>Bits of a projectile's number that count the projectiles of its shot, for a gun that fires several at once.</summary>
    private const int ProjectileBits = 8;

    /// <summary>
    /// Whether a projectile belongs to this shot: its number is the shot's, followed by its position among the shot's
    /// projectiles when the gun fires several at once.
    /// </summary>
    /// <param name="projectile">The projectile's number, as the client reports its hits.</param>
    /// <returns>Whether it does.</returns>
    public bool Fired(int projectile) => Number == (Stats.Firearm.ProjectilesPerShot > 1 ? projectile >> ProjectileBits : projectile);

    /// <summary>How far ARCs hear the shot, against one of ordinary loudness (<see cref="GunshotLoudness"/>).</summary>
    public double Reach => GunshotLoudness.Reach(Stats.Firearm.AiLoudness, Stats.AiNoise);

    /// <summary>The effect that burns what its projectiles hit; null for ordinary rounds.</summary>
    public BurningEffect? Burn => Stats.Firearm.Projectile is not { Effects: { Count: > 0 } effects } ? null
        : BurningEffects.All.FirstOrDefault(burn => effects.Any(effect => effect.EffectClass == burn.Definition.EffectClass));

    /// <summary>The number of the shot's first projectile, as a client would report its hits.</summary>
    public int FirstProjectile => Stats.Firearm.ProjectilesPerShot > 1 ? Number << ProjectileBits : Number;

    /// <summary>
    /// Whether the client's bullet reports say what the shot hit. The raid flies a launcher's rounds itself, and an energy
    /// shotgun's hits come with the client's input.
    /// </summary>
    public bool HitsReported => Stats.Firearm is { Projectile: not { Launched: not null }, Mechanism: not EnergyShotgunMechanism };

    /// <summary>
    /// The shot as it hits what lies behind its first target: a railgun's shot goes through up to so many, each taking less
    /// than the one before it. Any other projectile stops at the first.
    /// </summary>
    /// <param name="order">How many things the projectile hit before.</param>
    /// <returns>The shot with the damage it deals there; null when it does not get that far.</returns>
    public FiredShot? Behind(int order) => order < 0 ? null
        : order == 0 ? this
        : Stats.Firearm.Mechanism is RailgunMechanism railgun && order < railgun.MaxHits ? this with { Damage = Damage.Times(Math.Pow(railgun.DamagePerHit, order)) }
        : null;

    /// <summary>
    /// The shot as some of its pellets hit one target together: each deals an energy shotgun's damage once, up to the
    /// number that deals its full damage.
    /// </summary>
    /// <param name="pellets">How many of the pellets hit this part of the target.</param>
    /// <param name="before">How many hit other parts of it.</param>
    /// <returns>The shot with the damage they add; null when the target already takes the full damage.</returns>
    public FiredShot? Together(int pellets, int before)
    {
        if (pellets <= 0 || before < 0)
        {
            return null;
        }

        int counted = Stats.Firearm.Mechanism is EnergyShotgunMechanism shotgun ? Math.Min(pellets, shotgun.HitsForFullDamage - before) : 0;
        return counted > 0 ? this with { Damage = Damage.Times(counted) } : null;
    }
}

/// <summary>What the pellets of an energy shotgun's shot hit.</summary>
/// <param name="Shot">The shot.</param>
/// <param name="Aim">Where it went from and its direction.</param>
/// <param name="Hits">What its client says they hit.</param>
/// <param name="Range">How far the shot reaches, in centimetres.</param>
public sealed record PelletStrike(FiredShot Shot, WeaponAim Aim, PelletHits Hits, double Range);

/// <summary>The latest shots of one player's guns, by which the hits its client reports find the shot they come from.</summary>
internal sealed class FiredShots
{
    /// <summary>Shots kept: more than any gun fires while a projectile is in flight.</summary>
    private const int Kept = 128;

    /// <summary>The ticks after a shot in which its hits are accepted: longer than a bullet flies, with a slow connection's delay.</summary>
    private const uint MostTicks = 150;

    private readonly Queue<Entry> _shots = new(Kept);

    /// <summary>Remembers a shot, forgetting the oldest beyond those kept.</summary>
    /// <param name="shot">The shot.</param>
    /// <param name="frame">The input frame it was fired on.</param>
    internal void Add(FiredShot shot, uint frame)
    {
        if (_shots.Count == Kept)
        {
            _shots.Dequeue();
        }

        _shots.Enqueue(new Entry(shot, frame));
    }

    /// <summary>
    /// Takes the report of what a projectile hit, which its client sends once. Each gun counts its own shots, so several
    /// may have the number: the projectile is of the latest shot fired by the time of the report that still has it in
    /// flight. When none has, the input that fired it came after the report, and it is of the first one since.
    /// </summary>
    /// <param name="projectile">The projectile's number.</param>
    /// <param name="received">The newest input frame that had arrived with the report.</param>
    /// <returns>The shot, or null when no shot has the projectile in flight.</returns>
    internal FiredShot? Report(int projectile, uint received)
    {
        Entry? entry = _shots.LastOrDefault(entry => entry.Frame <= received && received - entry.Frame <= MostTicks && entry.Flies(projectile))
            ?? _shots.FirstOrDefault(entry => entry.Frame > received && entry.Flies(projectile));
        entry?.Reported.Add(projectile);
        return entry?.Shot;
    }

    /// <summary>Whether a projectile is a launcher's round, which the raid flies itself.</summary>
    /// <param name="projectile">The projectile's number.</param>
    /// <returns>True when a kept shot of a launcher has the number.</returns>
    internal bool FromLauncher(int projectile) => _shots.Any(entry => entry.Shot.Stats.Firearm.Projectile is { Launched: not null } && entry.Shot.Fired(projectile));

    /// <summary>The latest shot of a gun.</summary>
    /// <param name="gun">Inventory identity of the gun.</param>
    /// <returns>The shot, or null when none is kept.</returns>
    internal FiredShot? Latest(Guid gun) => _shots.LastOrDefault(entry => entry.Shot.Gun == gun)?.Shot;

    /// <summary>A shot, the input frame it was fired on, and which of its projectiles the client reported.</summary>
    private sealed record Entry(FiredShot Shot, uint Frame)
    {
        internal List<int> Reported { get; } = [];

        internal bool Flies(int projectile) =>
            Shot.HitsReported && Shot.Fired(projectile) && Reported.Count < Shot.Stats.Firearm.ProjectilesPerShot && !Reported.Contains(projectile);
    }
}
