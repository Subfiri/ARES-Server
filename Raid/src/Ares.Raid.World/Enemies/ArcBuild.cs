using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// Everything the raids build one kind of ARC from: its profile, and what the game data has of its own for each part of it.
/// An ability works only when both have it. Made once at startup; every raid reads it.
/// </summary>
public sealed record ArcBuild
{
    private readonly GameplayTagTable _tags;

    private ArcBuild(GameplayTagTable tags) => _tags = tags;

    /// <summary>How it moves, perceives, takes damage and fights, where the game data does not say.</summary>
    public required ArcProfile Profile { get; init; }

    /// <summary>Its parts and how they take damage.</summary>
    public required ArcDamageModel DamageModel { get; init; }

    /// <summary>The weapon it fires at its target, or null for an ARC without one it can fire (<see cref="UnknownWeapon"/>).</summary>
    public ArcWeapon? Weapon { get; private init; }

    /// <summary>
    /// The weapon it has but does not fire, because the states of its state machine are not known (<see cref="ArcClass.TurretStates"/>)
    /// or its profile does not tell how its grenades bounce (<see cref="ArcShootingProfile.Grenades"/>) or its homing missiles leave
    /// (<see cref="ArcShootingProfile.Missiles"/>); else null.
    /// </summary>
    public ArcWeapon? UnknownWeapon { get; private init; }

    // Whether it has a gun at all, and not only lasers it aims like one.
    private bool HasGun { get; init; }

    /// <summary>
    /// Whether its profile tells how it shoots or when it stomps, lets out a shockwave, fires a laser or shells the ground, but the game
    /// data has no such weapon, stomp, shockwave, laser or barrage: it was extracted by an older version, and the ARC does not use that attack.
    /// It cannot stomp either without how it moves for that (<see cref="ArcGait.Stomp"/>).
    /// </summary>
    public bool LacksAttacks => (HasGun && Profile.Shooting is not null && Weapon is null && UnknownWeapon is null) || (Profile.Stomp is not null && (Stomp is null || Walker?.Gait?.Stomp is null))
        || (Profile.Barrage is not null && Barrage is null)
        || (Profile.Hazards is not null && Hazards is null)
        || Profile.Shockwaves.Any(tuned => Explosions.All(wave => wave.CapabilityId != tuned.CapabilityId))
        || Profile.Lasers?.Choices.Any(choice => Lasers.All(laser => laser.CapabilityId != choice.CapabilityId)) == true;

    /// <summary>
    /// Whether it is a giant, but the game data does not tell how it walks and what it chooses from (<see cref="ArcWalker.Gait"/>,
    /// <see cref="ArcWalker.Moves"/>): it was extracted by an older version, and the ARC walks as its profile says.
    /// </summary>
    /// <param name="type">Which ARC it is.</param>
    public bool LacksGait(ArcClass type) => type.GroundAgent == GroundAgents.Giant && Walker is { Gait: null } or { Moves: null };

    /// <summary>The shotgun it has next to its weapon, or null for an ARC without one.</summary>
    public ArcWeapon? Shotgun { get; private init; }

    /// <summary>The weapon it shells the ground with, or null for an ARC without one.</summary>
    public ArcWeapon? Barrage { get; private init; }

    /// <summary>Its flamethrower, or null for an ARC without one.</summary>
    public ArcFlame? Flame { get; private init; }

    /// <summary>The explosion it blows itself up with, or null for an ARC that does not.</summary>
    public ArcExplosion? SelfDestruct { get; private init; }

    /// <summary>The ram it charges with, or null for an ARC that does not.</summary>
    public ArcRam? Ram { get; private init; }

    /// <summary>Its lasers.</summary>
    public IReadOnlyList<ArcLaser> Lasers { get; private init; } = [];

    /// <summary>The shrapnel blast it throws, or null for an ARC that throws none.</summary>
    public ArcShrapnel? Shrapnel { get; private init; }

    /// <summary>The mines, trails and the rest of what an ARC that lands or docks does, or null for any other.</summary>
    public ArcHazardSet? Hazards { get; init; }

    /// <summary>What a foot does it stomps with, or null for an ARC that does not stomp.</summary>
    public ArcExplosion? Stomp { get; private init; }

    /// <summary>All its explosions, its shockwaves among them.</summary>
    public IReadOnlyList<ArcExplosion> Explosions { get; private init; } = [];

    /// <summary>Its jumps.</summary>
    public IReadOnlyList<ArcJump> Jumps { get; private init; } = [];

    /// <summary>The tags of the gameplay cues of its take-off and its landing, or null for an ARC that does not jump as it walks.</summary>
    public (NetGameplayTag Takeoff, NetGameplayTag Impact)? JumpCues { get; private init; }

    /// <summary>Its body and joints, or null for an ARC that does not walk on legs.</summary>
    public ArcWalker? Walker { get; init; }

    /// <summary>The ways it learned to walk, or null for an ARC that walks by its profile.</summary>
    public ArcTrainedGaits? Gaits { get; init; }

    /// <summary>Finds an ARC's own game data.</summary>
    /// <param name="data">The game data.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="profile">Its profile.</param>
    /// <returns>What the raids build it from.</returns>
    /// <exception cref="GameDataException">The game data has no damage model for it, or lacks a tag of its jumps.</exception>
    public static ArcBuild From(GameDataSet data, ArcClass arc, ArcProfile profile)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(profile);
        string path = arc.Class.Class;
        IReadOnlyList<ArcExplosion> explosions = data.ArcExplosions.ByClass.GetValueOrDefault(path)?.Explosions ?? [];
        return new ArcBuild(data.GameplayTags)
        {
            Profile = profile,
            HasGun = arc.TurretStates.Count > 0,
            DamageModel = data.ArcDamage.ByClass.GetValueOrDefault(path)
                ?? throw new GameDataException($"The game data has no damage model for {path}. Run the ARES-GameDataExtract of this ARES version again."),
            Shotgun = arc.Shotgun is { } shotgun
                ? data.ArcWeapons.ByClass.GetValueOrDefault(path)?.Weapons.FirstOrDefault(weapon => weapon.CapabilityId == shotgun.CapabilityId && weapon.Pellets is not null)
                : null,
            Barrage = arc.Barrage is { } shelling
                ? data.ArcWeapons.ByClass.GetValueOrDefault(path)?.Weapons.FirstOrDefault(weapon => weapon.CapabilityId == shelling.CapabilityId && weapon is { Barrage: not null, Muzzles.Count: > 0 })
                : null,
            Flame = arc.Flamethrower is { } thrower
                ? data.ArcFlames.ByClass.GetValueOrDefault(path)?.Flames.FirstOrDefault(flame => flame.StateMachineClass == thrower.StateMachineClass)
                : null,
            SelfDestruct = explosions.FirstOrDefault(explosion => arc.TurretStates.ContainsKey(explosion.StateMachineClass)),
            Ram = arc.Ram is { } charge ? data.ArcRams.ByClass.GetValueOrDefault(path)?.Rams.FirstOrDefault(ram => ram.CapabilityId == charge.CapabilityId) : null,
            Lasers = data.ArcLasers.ByClass.GetValueOrDefault(path)?.Lasers ?? [],
            Shrapnel = arc.Shrapnel is { } burst
                ? data.ArcShrapnel.ByClass.GetValueOrDefault(path)?.Blasts.FirstOrDefault(blast => blast.Weapon.CapabilityId == burst.CapabilityId)
                : null,
            Hazards = arc.Landing is not null || arc.Docking is not null ? data.ArcHazards.ByClass.GetValueOrDefault(path) : null,
            Stomp = arc.Stomp is { } foot ? explosions.FirstOrDefault(explosion => explosion.CapabilityId == foot.CapabilityId && explosion.Stomp is not null) : null,
            Explosions = explosions,
            Jumps = data.ArcJumps.ByClass.GetValueOrDefault(path)?.Jumps ?? [],
            JumpCues = arc.Jumps.Count > 0 ? (Tag(data.GameplayTags, GameNames.ArcJumpCues.Takeoff), Tag(data.GameplayTags, GameNames.ArcJumpCues.Impact)) : null,
            Walker = data.ArcWalkers.ByClass.GetValueOrDefault(path),
        }.Armed(arc, data.ArcWeapons.ByClass.GetValueOrDefault(path)?.Weapons ?? []);
    }

    /// <summary>The same ARC with other weapons: it fires the first it knows how to, of those with a muzzle that fire single shots, bursts or a procedural activation pattern. A shotgun (<see cref="Shotgun"/>) and a barrage (<see cref="Barrage"/>) are not among them.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="weapons">Its weapons.</param>
    /// <returns>The ARC with <see cref="Weapon"/> or <see cref="UnknownWeapon"/> set, or neither when it has no such weapon.</returns>
    internal ArcBuild Armed(ArcClass arc, IReadOnlyList<ArcWeapon> weapons)
    {
        ArcWeapon[] candidates =
        [
            .. weapons.Where(static candidate => candidate is
            {
                Pellets: null,
                Barrage: null,
                Pattern.Kind: ArcActivationPatternKind.Single or ArcActivationPatternKind.Burst or ArcActivationPatternKind.Procedural,
                Muzzles.Count: > 0,
            }),
        ];
        ArcWeapon? known = candidates.FirstOrDefault(weapon => arc.TurretStates.ContainsKey(weapon.StateMachineClass)
            && (weapon.Mortar?.Scatter is null || Profile.Shooting?.Grenades is not null)
            && (weapon.Missile?.Homing is null || Profile.Shooting?.Missiles is not null));
        return this with { Weapon = known, UnknownWeapon = known is null ? candidates.FirstOrDefault() : null };
    }

    /// <summary>The gameplay cue of its flame: the tags of the part it leaves, then the flamethrower's.</summary>
    /// <param name="ability">Static id of its flamethrower's ability class.</param>
    /// <returns>The cue, or null for an ARC that uses no flamethrower.</returns>
    /// <exception cref="GameDataException">The game data lacks one of its tags.</exception>
    public SourcedGameplayCue? FlameCue(ulong ability) => this is { Flame: { } flame, Profile.Flame: not null }
        ? new SourcedGameplayCue(Tag(GameNames.BurningTags.Flame), [.. DamageModel.Parts[flame.PartIds[0]].Tags.Select(Tag), Tag(GameNames.BurningTags.Flamethrower)],
            new NetObjectReference(ability))
        : null;

    private NetGameplayTag Tag(string name) => Tag(_tags, name);

    private static NetGameplayTag Tag(GameplayTagTable tags, string name) => tags.Find(name) ?? throw new GameDataException($"The game data has no gameplay tag {name}");
}
