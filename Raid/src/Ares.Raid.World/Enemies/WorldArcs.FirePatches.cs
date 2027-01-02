using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies;

/// <summary>A player in ground on fire.</summary>
/// <param name="Fire">The fire.</param>
/// <param name="Target">The player's <see cref="ArcAiState.TargetComponentName"/> component.</param>
/// <param name="Flame">The flame that touches the player, in world centimetres.</param>
/// <param name="Impact">Where it does, in world centimetres.</param>
/// <param name="Normal">The way out of the player there (unit).</param>
public sealed record ArcGroundFireHit(WorldArcFire Fire, ulong Target, Vector3D Flame, Vector3D Impact, Vector3D Normal);

/// <summary>
/// The ground on fire. ARCs set it on fire when they die (<see cref="WorldFirePatch"/>), for those whose flame profile has it, and
/// where their lasers go (<see cref="WorldScorch"/>): that burns on after its ARC, wreck and all, and burns players only. What raiders
/// use leaves fire too (<see cref="StartFire"/>), which burns ARCs as well.
/// </summary>
public sealed partial class WorldArcs
{
    // Name of the log line of each patch of fire.
    private const string GroundFireEventName = "raid_arc_ground_fire";

    // Sets the throw of a fire apart from its ARC's movement and weapons, which are drawn with the same seed.
    private const int GroundFireSalt = 0x46495245;

    private readonly List<WorldArcFire> _fires = [];
    private int _firesLit;

    /// <summary>The ground that burns now.</summary>
    public IReadOnlyList<WorldArcFire> Fires => _fires;

    /// <summary>Where players in such a fire are reported, each at every moment it burns; without, nowhere.</summary>
    public Action<ArcGroundFireHit>? GroundFireLanded { get; init; }

    /// <summary>Spreads incendiary fire on the ground where a launched round with <see cref="IncendiaryFireSpread.IncendiarySpreadAscended"/> hit an ARC.</summary>
    /// <param name="arcIndex">Index of the struck ARC.</param>
    /// <param name="location">Where the explosion went off, in world centimetres.</param>
    /// <param name="impactItem">The projectile's <see cref="FirearmProjectile.ImpactItem"/> class path.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True when a fire patch was spawned.</returns>
    public bool IgniteImpact(int arcIndex, Vector3D location, string? impactItem, double now)
    {
        if (Collision is null || (uint)arcIndex >= (uint)_arcs.Count
            || IncendiaryFireSpread.Of(impactItem) is not { } spread
            || spread != IncendiaryFireSpread.IncendiarySpreadAscended)
        {
            return false;
        }

        if (_builds.Values.Select(build => build.Profile.Flame).FirstOrDefault(flame => flame?.GroundFire is not null) is not { GroundFire: { } fire } profile)
        {
            return false;
        }

        WorldArc arc = _arcs[arcIndex];
        int number = _firesLit++;
        int seed = _motions[arcIndex].Seed ^ GroundFireSalt ^ (number * 397);
        _fires.Add(new WorldFirePatch(
            number,
            arc,
            location,
            new Rotator(0, 0, 0),
            now,
            new ArcTargetBody(profile.TargetHalfHeight, profile.TargetRadius, profile.TargetHalfHeight),
            fire,
            Collision,
            new Random(seed),
            ArcFireLook.IncendiarySpreadAscended,
            spread.MaxParticles ?? ArcFirePatches.MaxFlames,
            spread.Lifetime ?? ArcFirePatches.Seconds,
            spread.ApplyGameplayEffectTickRate));
        DamageEvents.Add(new ArcDamageLogEntry(GroundFireEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(arc)} ignited by {impactItem} at ({location.X:0}, {location.Y:0}, {location.Z:0})")));
        return true;
    }

    // An ARC that just died leaves its fire where it is. Without collision there is no ground to burn.
    private void LeaveFire(WorldArc arc, ArcMotion motion, double now)
    {
        if (Collision is null || _builds[arc.Class].Profile.Flame is not { GroundFire: { } fire } profile)
        {
            return;
        }

        ArcPose pose = Pose(arc);
        const double Degrees = 180 / Math.PI;
        GroundFireKind kind = new(ArcFirePatches.Kind, ArcFireLook.Patch, BurningEffects.Fire, fire, BodyFor(profile));
        _fires.Add(new WorldFirePatch(_firesLit++, arc, pose.Location, new Rotator(pose.Pitch * Degrees, pose.Yaw * Degrees, pose.Roll * Degrees), now, kind,
            Collision, new Random(motion.Seed ^ GroundFireSalt)));
        DamageEvents.Add(new ArcDamageLogEntry(GroundFireEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(arc)} leaves fire at ({pose.Location.X:0}, {pose.Location.Y:0}, {pose.Location.Z:0})")));
    }

    /// <summary>
    /// Something a raider threw, fired or put down sets the ground on fire. Its balls fly like those of a dead Fireball, which are the
    /// only ones whose flight is known. It burns raiders and ARCs alike.
    /// </summary>
    /// <param name="fire">What it leaves.</param>
    /// <param name="look">What that is to clients.</param>
    /// <param name="place">Where, in world centimetres.</param>
    /// <param name="by">Who did it and with what.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>The fire; null without collision, as there is no ground to burn then.</returns>
    internal WorldFirePatch? StartFire(GroundFireDefinition fire, ArcFireLook look, Vector3D place, FireStarter by, double now)
    {
        if (Collision is null || !_builds.TryGetValue(Arcs.Fireball, out ArcBuild? build) || build.Profile.Flame is not { GroundFire: { } balls } profile)
        {
            return null;
        }

        BurningEffect burn = BurningEffects.All.FirstOrDefault(burn => burn.Definition.EffectClass == fire.Effect) ?? BurningEffects.Fire;
        int number = _firesLit++;
        WorldFirePatch patch = new(number, null, place, default, now, new GroundFireKind(fire, look, burn, balls, BodyFor(profile)), Collision, new Random(number ^ GroundFireSalt)) { Raider = by };
        _fires.Add(patch);
        DamageEvents.Add(new ArcDamageLogEntry(GroundFireEventName, string.Create(CultureInfo.InvariantCulture,
            $"{by.Item} of 0x{by.By.Pawn:x} leaves fire at ({place.X:0}, {place.Y:0}, {place.Z:0})")));
        return patch;
    }

    // The size of a player for the fire.
    private static ArcTargetBody BodyFor(ArcFlameProfile profile) => new(profile.TargetHalfHeight, profile.TargetRadius, profile.TargetHalfHeight);

    /// <inheritdoc/>
    WorldScorch? IArcSurroundings.Scorch(WorldArc arc, ArcLaserScorch scorch, ArcTargetBody body, Vector3D location, Double3 normal, double now)
    {
        if (BurningEffects.All.FirstOrDefault(burn => burn.Definition.EffectClass == scorch.Effect) is not { } effect)
        {
            return null;
        }

        WorldScorch ground = new(_firesLit++, arc, scorch, effect, location, normal, now, body);
        _fires.Add(ground);
        return ground;
    }

    // Every fire spreads on and burns whoever stands in it, until it is out.
    private void SpreadFire(double now)
    {
        if (_fires.Count == 0)
        {
            return;
        }

        IReadOnlyList<ArcSensedPlayer> players = Players?.Invoke() ?? [];
        List<ArcGroundFireHit> landed = [];
        foreach (WorldArcFire fire in _fires)
        {
            landed.AddRange(fire.Advance(now, players));
        }

        // What burns may leave fire of its own as it dies, but not at once: that comes with the burn's damage.
        ArcBlastBody[]? bodies = null;
        foreach (WorldFirePatch patch in _fires.OfType<WorldFirePatch>())
        {
            if (patch is { Burned: true, Raider: { } by })
            {
                BurnArcs(patch, by, bodies ??= [.. Bodies], now);
            }
        }

        _fires.RemoveAll(fire => fire.EndsAt <= now);
        foreach (ArcGroundFireHit hit in landed)
        {
            GroundFireLanded?.Invoke(hit);
        }
    }

    // The ARCs in a raider's fire burn. One that did not burn yet goes into combat on who lit it.
    private void BurnArcs(WorldFirePatch patch, FireStarter by, IReadOnlyList<ArcBlastBody> bodies, double now)
    {
        foreach (ArcBlastBody body in bodies)
        {
            ArcMotion motion = _motions[body.Index];
            if (motion.Health is not { Life: not ArcLife.Dead } health || patch.Shares(body, health.Health) is not { Count: > 0 } shares)
            {
                continue;
            }

            bool fresh = motion.Burn is null;
            SetAlight(motion, shares, patch.Burn, by.By.Pawn, now, by.Item, by.ItemUseId);
            if (fresh && !by.By.Vanished)
            {
                Provoke(_arcs[body.Index], by.By.Target, by.By.Location, now);
            }
        }
    }
}
