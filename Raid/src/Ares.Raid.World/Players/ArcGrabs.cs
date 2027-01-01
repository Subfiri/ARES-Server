using System.Globalization;
using Ares.Common.Game.Players;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Players;

/// <summary>The raid's players as ARCs hold on to them (<see cref="PlayerGrabs"/>): a bite deals the damage of its effect.</summary>
/// <param name="raid">The raid.</param>
internal sealed class ArcGrabs(RaidWorld raid) : IArcGrabs
{
    /// <inheritdoc/>
    public bool Grab(WorldArc arc, ulong target) => raid.PlayerOf(target) is { } player && player.Grabs.Grab(arc.Index, Now, HeadingTo(arc, player));

    /// <inheritdoc/>
    public bool Holds(WorldArc arc, ulong target) => raid.PlayerOf(target) is { } player && player.Grabs.HeldBy(arc.Index);

    /// <summary>Lets go of a player, also of one who vanished while it held on.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="target">The player's target component.</param>
    public void Release(WorldArc arc, ulong target) =>
        raid.Players.FirstOrDefault(player => raid.State.FindPlayer(player.Id)?.AiTarget == target)?.Grabs.Release(arc.Index, Now);

    /// <inheritdoc/>
    public void Bite(WorldArc arc, ulong target, Vector3D location)
    {
        if (raid.PlayerOf(target) is not { } player)
        {
            return;
        }

        PlayerHitSource shown = new(arc.Guid, arc.Index, null, location, location, new Vector3D(0, 0, 1), raid.GameData.Data.Names.BiteDamageTag);
        _ = raid.PlayerDamage.Apply(player, new PlayerHit([new PlayerDamagePart(ArcDamageType.Blunt, GrabbedEffects.BiteDamage)], null),
            string.Create(CultureInfo.InvariantCulture, $"{arc.Class.Name} {arc.Index} bite"), shown);
    }

    private double Now => raid.WorldSeconds(raid.Clock());

    // The heading an ARC is in, seen from a player and relative to where their character faces.
    private double HeadingTo(WorldArc arc, RaidPlayer player)
    {
        Vector3D place = raid.Arcs.Pose(arc).Location;
        return player.Motion?.Motion is { Position: var stands, Yaw: { } faces } ? Math.Atan2(place.Y - stands.Y, place.X - stands.X) - faces : 0;
    }
}
