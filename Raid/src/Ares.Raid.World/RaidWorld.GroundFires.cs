using System.Globalization;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>What grenades, rounds and traps of raiders leave where they go off: clouds and fires.</content>
public sealed partial class RaidWorld
{
    // What each kind of fire on the ground is to clients, by class path.
    private readonly Dictionary<string, ArcFireLook> _fireLooks = new(StringComparer.Ordinal);

    /// <summary>
    /// Something a raider used leaves what its game data names, whatever that is: a fire (<see cref="StartFire"/>) or a cloud of gas or
    /// smoke (<see cref="Gas"/>).
    /// </summary>
    /// <param name="left">Class path of what it leaves; null for nothing.</param>
    /// <param name="place">Where, in world centimetres.</param>
    /// <param name="owner">Who used it, whom kills and damage count for.</param>
    /// <param name="item">Technical name of what they used.</param>
    /// <param name="world">Raid world time it goes off.</param>
    /// <param name="itemUseId">Identifier of the single thrown or placed item, or 0 for none.</param>
    /// <returns>Whether it left something; false for a class the raid does not know.</returns>
    internal bool Leave(string? left, Vector3D place, RoundShooter owner, string item, double world, long itemUseId = 0)
    {
        if (GasClouds.Of(left) is not { } cloud)
        {
            return left is not null && StartFire(left, place, owner, item, itemUseId) is not null;
        }

        Gas.Spread(cloud, place, world);
        return true;
    }

    // What an exploding round of a launcher leaves.
    private void LeaveOfRound(string left, Vector3D place, RoundShooter shooter, string launcher) =>
        Leave(left, place, shooter, launcher, WorldSeconds(Clock()));

    /// <summary>
    /// Sets the ground on fire for a raider. The fire burns every raider it may hurt, its owner and their squad too, and every ARC; the
    /// damage and the kills count for its owner.
    /// </summary>
    /// <param name="fireClass">Class path of the fire: any of the game data's (<see cref="GroundFireDefinition"/>).</param>
    /// <param name="place">Where, in world centimetres.</param>
    /// <param name="owner">Who did it.</param>
    /// <param name="item">Technical name of the item that did it.</param>
    /// <param name="itemUseId">Identifier of the single thrown or placed item, or 0 for none.</param>
    /// <returns>The fire; null for a class that is none, or on a map without collision.</returns>
    private WorldFirePatch? StartFire(string fireClass, Vector3D place, RoundShooter owner, string item, long itemUseId = 0) =>
        GameData.Data.Items.GroundFiresByClass.TryGetValue(fireClass, out GroundFireDefinition? fire)
            ? Arcs.StartFire(fire, LookOf(fire), place, new FireStarter(owner, item, itemUseId), Clock())
            : null;

    private ArcFireLook LookOf(GroundFireDefinition fire)
    {
        if (_fireLooks.TryGetValue(fire.FireClass, out ArcFireLook? known))
        {
            return known;
        }

        int index = GameData.Data.Items.GroundFiresByClass.Keys.Order(StringComparer.Ordinal).ToList().IndexOf(fire.FireClass);
        ArcFireLook look = ArcFireLook.Of(fire, index);
        _fireLooks[fire.FireClass] = look;
        return look;
    }

    // A raider in the fire of another one, or in their own.
    private void BurnInFireOf(FireStarter by, ArcGroundFireHit hit)
    {
        if (Unsheltered(hit.Target) is not { } player || !CanHurt(by.By.Id, player))
        {
            return;
        }

        PlayerHitSource shown = new(by.By.Pawn, null, null, hit.Flame, hit.Impact, hit.Normal, GameData.Data.Names.ThermalDamageTag) { Item = by.Item, ItemUseId = by.ItemUseId };
        BurnSource source = new(by.By.Id == 0 ? $"{by.Item} fire" : string.Create(CultureInfo.InvariantCulture, $"player {by.By.Id} ({by.Item} fire)"), shown)
        {
            Attacker = by.By.Id == 0 || by.By.Id == player.Id ? null : by.By.Id,
        };
        player.Burning.Apply(hit.Fire.Burn, source, WorldSeconds(Clock()));
    }
}
