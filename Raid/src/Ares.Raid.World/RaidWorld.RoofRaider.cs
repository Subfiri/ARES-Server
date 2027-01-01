using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Players;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The raider on the roof in a new player's first raid: whom they notice, and the shots between them and the player.</content>
public sealed partial class RaidWorld
{
    // How far from the raider's place a hit on them can be, in centimetres. A guess with room to spare: their animation moves them, and
    // only the client knows how far.
    private const double RoofRaiderReach = 1000;

    /// <summary>The raider on the roof, or null in every other raid. Advanced on the game loop only.</summary>
    public RoofRaider? RoofRaider { get; }

    /// <summary>How clients get the raider on the roof, or null in every other raid.</summary>
    public RoofRaiderCatalog? RoofRaiderCatalog { get; }

    private SightLines RoofRaiderSight => field ??= new SightLines(Collision, SightBlockers);

    private void AdvanceRoofRaider(double now)
    {
        if (RoofRaider is not { Dead: false } raider)
        {
            return;
        }

        if (raider.WokenAt is null && Players.FirstOrDefault(player => StandsAt(player) is { } at && raider.Design.Triggers.Any(box => box.Touches(at, PlayerStartCapsule.Group))) is { } passing)
        {
            raider.Wake(passing.Id, now);
        }

        raider.Advance(now);
        if (!raider.Ready(now) || Player(raider.Target) is not { } target || StandsAt(target) is not { } feet)
        {
            return;
        }

        Vector3D chest = feet with { Z = feet.Z + PlayerStartCapsule.Group.HalfHeight };
        if (RoofRaiderSight.Clearness(raider.Muzzle, chest, 0) > 0 && raider.Shoot(now))
        {
            LandRoofRaiderShot(raider, target, chest);
        }
    }

    // Lands a shot of the raider on the body of their target.
    private void LandRoofRaiderShot(RoofRaider raider, RaidPlayer target, Vector3D chest)
    {
        Vector3D normal = (Double3.From(raider.Muzzle) - Double3.From(chest)).Normalized().ToVector3D();
        PlayerHitSource shown = new(0, null, null, raider.Muzzle, chest, normal, GameData.Data.Names.BulletDamageTag)
        {
            Item = GameData.Items.Carried.Values.FirstOrDefault(item => item.DataAsset == raider.Design.Weapon)?.TechnicalName,
        };
        PlayerDamage.Apply(target, GameData.PlayerHitZones.CapsuleHit(ArcDamageType.Blunt, raider.Design.WeaponDamage, 0.5), "raider on the roof", shown);
    }

    // Whether the object a client hit, by its network id, is the raider on the roof.
    private bool IsRoofRaider(ulong actor) => RoofRaiderCatalog?.Actor == actor;

    // Lands a player's bullet on the raider on the roof, if the client says it hit them and it went there.
    private void HurtRoofRaider(BulletHit hit)
    {
        if (RoofRaider is not null && IsRoofRaider(hit.Actor) && hit.Shot is { Damage: { Damage.Physical: > 0 } damage }
            && ArcRoutes.Distance(hit.ImpactPoint, RoofRaider.Muzzle) <= RoofRaiderReach)
        {
            RoofRaider.Hurt(hit.Shooter, new RoofRaiderHit(State.FindPlayer(hit.Shooter)?.Pawn ?? 0, damage.Damage.Physical * Falloff(hit, damage),
                Shooter(hit)?.Location ?? hit.TraceStart, hit.ImpactPoint, hit.Hit.ImpactNormal), hit.At);
        }
    }
}
