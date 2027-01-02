using System.Globalization;
using Ares.Common.Game.Players;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World;

// What ARCs do to the players they hit.
public sealed partial class RaidWorld
{
    /// <summary>
    /// Lands an ARC's bullet on the player it reached (<see cref="WorldArcs.BulletLanded"/>): the weapon's damage on the zone
    /// at the bullet's height on the capsule, through <see cref="PlayerDamage"/>, and the stun of a weapon whose bullets carry
    /// it (<see cref="PlayerElectrification"/>), which only a player still up takes. A player who left the raid, left it with
    /// an elevator or vanished meanwhile takes nothing.
    /// </summary>
    /// <param name="hit">The bullet.</param>
    /// <returns>What the hit did; null when it landed on no one or its weapon deals no damage.</returns>
    public PlayerDamageOutcome? ApplyArcBullet(ArcBulletHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (PlayerOf(hit.Target) is not { } player || GameData.PlayerHitZones.ArcWeaponHit(hit.Weapon, hit.HeightFraction) is not { } damage)
        {
            return null;
        }

        PlayerHitSource shown = new(hit.ArcGuid, hit.Arc, hit.Weapon.Ability.ProjectileClass, hit.Muzzle, hit.Impact, hit.Normal, GameData.Data.Names.BulletDamageTag);
        PlayerDamageOutcome outcome = PlayerDamage.Apply(player, damage, string.Create(CultureInfo.InvariantCulture, $"{hit.Class.Name} {hit.Arc}"), shown);
        if (hit.Weapon.Ability.DamageEffects.Contains(ElectrifiedEffects.Stun.EffectClass, StringComparer.Ordinal))
        {
            player.Electrification.Electrify(WorldSeconds(Clock()));
        }

        return outcome;
    }

    /// <summary>
    /// Sets a player in an ARC's flame on fire (<see cref="WorldArcs.FlameLanded"/>), or keeps them burning: the damage comes
    /// from the burn (<see cref="PlayerBurning"/>). A player who left the raid, left it with an elevator or vanished
    /// meanwhile does not burn.
    /// </summary>
    /// <param name="hit">The flame and who is in it.</param>
    public void ApplyArcFlame(ArcFlameHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (PlayerOf(hit.Target) is not { } player || BurningEffects.All.FirstOrDefault(burn => burn.Definition.EffectClass == hit.Flame.DamageEffect) is not { } effect)
        {
            return;
        }

        PlayerHitSource shown = new(hit.Arc.Guid, hit.Arc.Index, null, hit.Muzzle, hit.Impact, hit.Normal, GameData.Data.Names.ThermalDamageTag);
        player.Burning.Apply(effect, new BurnSource(string.Create(CultureInfo.InvariantCulture, $"{hit.Arc.Class.Name} {hit.Arc.Index} flame"), shown)
        {
            ExtraDamage = hit.Profile.ShieldBypass > 0 ? [new PlayerDamagePart(ArcDamageType.ArmorBypass, hit.Profile.ShieldBypass)] : [],
        }, WorldSeconds(Clock()));
    }

    /// <summary>
    /// Sets a player near a charging ARC on fire (<see cref="WorldArcs.BurnLanded"/>), or keeps them burning. A player who
    /// left the raid, left it with an elevator or vanished meanwhile does not burn.
    /// </summary>
    /// <param name="hit">The ARC and who is near it.</param>
    public void ApplyArcBurn(ArcBurnLanding hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (PlayerOf(hit.Target) is not { } player || BurningEffects.All.FirstOrDefault(burn => burn.Definition.EffectClass == hit.Effect) is not { } effect)
        {
            return;
        }

        Vector3D back = (Double3.From(hit.Origin) - Double3.From(hit.Impact)).Normalized().ToVector3D();
        PlayerHitSource shown = new(hit.Arc.Guid, hit.Arc.Index, null, hit.Origin, hit.Impact, back, GameData.Data.Names.ThermalDamageTag);
        player.Burning.Apply(effect, new BurnSource(string.Create(CultureInfo.InvariantCulture, $"{hit.Arc.Class.Name} {hit.Arc.Index} charge"), shown), WorldSeconds(Clock()));
    }

    /// <summary>
    /// Sets a player who stands on burning ground on fire (<see cref="WorldArcs.GroundFireLanded"/>), or keeps them
    /// burning. A player who left the raid, left it with an elevator or vanished meanwhile does not burn.
    /// </summary>
    /// <param name="hit">The fire and who is in it.</param>
    private void ApplyGroundFire(ArcGroundFireHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (hit.Fire is { Arc: null, Raider: { } by })
        {
            BurnInFireOf(by, hit);
            return;
        }

        if (hit.Fire.Arc is not { } arc || PlayerOf(hit.Target) is not { } player)
        {
            return;
        }

        PlayerHitSource shown = new(arc.Guid, arc.Index, null, hit.Flame, hit.Impact, hit.Normal, GameData.Data.Names.ThermalDamageTag);
        player.Burning.Apply(hit.Fire.Burn, new BurnSource(string.Create(CultureInfo.InvariantCulture, $"{arc.Class.Name} {arc.Index} {hit.Fire.Name}"), shown), WorldSeconds(Clock()));
    }

    /// <summary>
    /// Lands an ARC's explosion on a player it reached (<see cref="WorldArcs.BlastLanded"/>), through
    /// <see cref="PlayerDamage"/>. A player who left the raid, left it with an elevator or vanished meanwhile takes nothing,
    /// and neither does one who is sheltered (<see cref="RaidPlayer.Sheltered"/>).
    /// The damage of a stun comes with it: one who cannot be stunned now is only pushed.
    /// </summary>
    /// <param name="hit">The explosion and what the player takes of it.</param>
    /// <returns>What the hit did; null when it landed on no one or did not stun who it should.</returns>
    public PlayerDamageOutcome? ApplyArcBlast(ArcBlastLanding hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (PlayerOf(hit.Player.Target) is not { Sheltered: false } player)
        {
            return null;
        }

        player.Shove(hit.Player.Push);
        if (hit.Effect == ElectrifiedEffects.GiantStun.EffectClass && !player.Electrification.Electrify(WorldSeconds(Clock()), ElectrifiedEffects.GiantStun))
        {
            return null;
        }

        if (hit.Stun == ElectrifiedEffects.TrailStun.EffectClass)
        {
            player.Electrification.Electrify(WorldSeconds(Clock()), ElectrifiedEffects.TrailStun);
        }

        Vector3D toward = hit.Player.Direction;
        bool blunt = hit.Player.Hit.Damage.All(part => part.Type == ArcDamageType.Blunt);
        bool electric = hit.Player.Hit.Damage.All(part => part.Type == ArcDamageType.Shock);
        PlayerHitSource shown = new(hit.Arc.Guid, hit.Arc.Index, null, hit.Origin, hit.Origin, new Vector3D(-toward.X, -toward.Y, -toward.Z),
            blunt ? GameData.Data.Names.BluntDamageTag : electric ? GameData.Data.Names.ElectricDamageTag : GameData.Data.Names.ExplosiveDamageTag);
        return PlayerDamage.Apply(player, hit.Player.Hit, string.Create(CultureInfo.InvariantCulture, $"{hit.Arc.Class.Name} {hit.Arc.Index} explosion"), shown);
    }

    /// <summary>
    /// Lands an ARC's charge on a player it ran into (<see cref="WorldArcs.RamLanded"/>), through <see cref="PlayerDamage"/>.
    /// A player who left the raid, left it with an elevator or vanished meanwhile takes nothing.
    /// </summary>
    /// <param name="hit">The charge and what the player takes of it.</param>
    /// <returns>What the hit did; null when it landed on no one.</returns>
    public PlayerDamageOutcome? ApplyArcRam(ArcRamLanding hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (PlayerOf(hit.Target) is not { } player)
        {
            return null;
        }

        player.Shove(hit.Push);
        Vector3D back = (Double3.From(hit.Origin) - Double3.From(hit.Impact)).Normalized().ToVector3D();
        PlayerHitSource shown = new(hit.Arc.Guid, hit.Arc.Index, null, hit.Origin, hit.Impact, back, GameData.Data.Names.BluntDamageTag);
        return PlayerDamage.Apply(player, hit.Hit, string.Create(CultureInfo.InvariantCulture, $"{hit.Arc.Class.Name} {hit.Arc.Index} charge"), shown);
    }

    /// <summary>
    /// Lands an ARC's laser on a player it touches (<see cref="WorldArcs.LaserLanded"/>), through <see cref="PlayerDamage"/>.
    /// A player who left the raid, left it with an elevator or vanished meanwhile takes nothing.
    /// </summary>
    /// <param name="hit">The laser and who it touches.</param>
    private void ApplyArcLaser(ArcLaserLanding hit)
    {
        if (PlayerOf(hit.Target) is not { } player)
        {
            return;
        }

        bool burns = hit.Laser.Damage.All(static damage => damage.Type == ArcDamageType.Thermal);
        PlayerHitSource shown = new(hit.Arc.Guid, hit.Arc.Index, null, hit.Muzzle, hit.Impact, hit.Normal, burns ? GameData.Data.Names.ThermalDamageTag : GameData.Data.Names.BluntDamageTag);
        PlayerHit damage = new([.. hit.Laser.Damage.Select(part => new PlayerDamagePart(part.Type, part.Amount * hit.Doses))], null);
        PlayerDamage.Apply(player, damage, string.Create(CultureInfo.InvariantCulture, $"{hit.Arc.Class.Name} {hit.Arc.Index} laser"), shown);
    }

    /// <summary>
    /// Lands the body or a leg of a walking ARC on a player it runs into (<see cref="WorldArcs.BumpLanded"/>), through
    /// <see cref="PlayerDamage"/>, unless one did a moment ago. A touch that neither hurts nor pushes is none. A player who
    /// left the raid, left it with an elevator or vanished meanwhile takes nothing.
    /// </summary>
    /// <param name="hit">The hit.</param>
    /// <returns>What it did; null when it landed on no one or did not hurt.</returns>
    public PlayerDamageOutcome? ApplyArcBump(ArcBumpLanding hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        bool hurts = hit.Hit.Damage.Any(part => part.Amount > 0);
        if ((!hurts && hit.Push.Strength == ForceMagnitude.None) || PlayerOf(hit.Target) is not { } player || !player.Bump(Clock(), hit.ImmuneSeconds))
        {
            return null;
        }

        player.Shove(hit.Push);
        if (!hurts)
        {
            return null;
        }

        Vector3D back = (Double3.From(hit.Origin) - Double3.From(hit.Impact)).Normalized().ToVector3D();
        PlayerHitSource shown = new(hit.Arc.Guid, hit.Arc.Index, null, hit.Origin, hit.Impact, back, GameData.Data.Names.BluntDamageTag);
        return PlayerDamage.Apply(player, hit.Hit, string.Create(CultureInfo.InvariantCulture, $"{hit.Arc.Class.Name} {hit.Arc.Index} body"), shown);
    }
}
