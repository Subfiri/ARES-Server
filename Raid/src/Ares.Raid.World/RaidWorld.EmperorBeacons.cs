using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The Emperor Beacons, and the panels the Redirection condition opens to give them out.</content>
public sealed partial class RaidWorld
{
    /// <summary>The Emperor Beacons raiders set down. Used on the game loop only.</summary>
    public WorldBeacons Beacons { get; } = new();

    /// <summary>What clients are sent about the beacons.</summary>
    internal BeaconBunches BeaconBunches { get; }

    /// <summary>The drops the beacons call. Used on the game loop only.</summary>
    public BeaconDrops BeaconDrops { get; }

    /// <summary>What clients are sent about the drops.</summary>
    internal BeaconDropBunches BeaconDropBunches { get; }

    /// <summary>The debris that comes down before those drops. Used on the game loop only.</summary>
    public FallingDebris Debris { get; }

    /// <summary>What clients are sent about the debris.</summary>
    internal DebrisBunches DebrisBunches { get; }

    /// <summary>The panels with an Emperor Beacon, or null on a map without any.</summary>
    public BeaconPanelStates? BeaconPanels { get; }

    /// <summary>How clients get the panels, or null on a map without any.</summary>
    public BeaconPanelCatalog? BeaconPanelCatalog { get; }

    // Moves the panels on. One that opens calls the ARCs around it, and a lid that shuts pushes away whoever is in its way.
    private void AdvanceBeaconPanels(double now, double world)
    {
        if (BeaconPanels is null)
        {
            return;
        }

        BeaconPanels.Advance(world);
        while (BeaconPanels.TryTakeOpening(out BeaconPanel? opening))
        {
            Arcs.CallTo($"panel {opening.Actor}", opening.Location, BeaconPanelClasses.CallRange, BeaconPanelClasses.MostCalled, GameData.EmperorBeacons.CallSeconds, now);
        }

        while (BeaconPanels.TryTakeClosing(out BeaconPanel? closing))
        {
            foreach (RaidPlayer player in Players)
            {
                if (player is { Left: false, Departed: false, Vitals.IsDead: false, Motion.Motion.Position: var feet } && closing.Lid.Touches(feet, PlayerStartCapsule.Group))
                {
                    player.Shove(new Push(BeaconPanelClasses.LidPush, AwayFrom(closing.Lid.Center, feet)));
                }
            }
        }
    }

    // Lands the drops that are due. One that lands hurts and pushes away whoever is below, and calls the ARCs around it.
    private void AdvanceBeaconDrops(double now, double world)
    {
        BeaconDrops.Advance(world);
        while (BeaconDrops.TryTakeLanding(out RaidBeacon? beacon))
        {
            Impact(beacon, beacon.Place.Location, beacon.Beacon.Drop.Landing);
            Arcs.CallTo($"drop {beacon.Index}", beacon.Place.Location, BeaconPanelClasses.CallRange, BeaconPanelClasses.MostCalled, GameData.EmperorBeacons.CallSeconds, now);
        }
    }

    // Lands the debris that is due, which hurts and pushes away whoever is near.
    private void AdvanceDebris(double world)
    {
        Debris.Advance(world);
        while (Debris.TryTakeLanding(out DebrisPiece? piece))
        {
            Impact(piece.Beacon, piece.Location, piece.Debris.Impact);
        }
    }

    // What a beacon called hits a place.
    private void Impact(RaidBeacon beacon, Vector3D place, BeaconImpact impact) =>
        Impact(beacon.Owner, beacon.Beacon.TechnicalName, place, impact);

    // Something falling from the sky hits a place, hurting and pushing whoever stands below.
    private void Impact(long owner, string name, Vector3D place, BeaconImpact impact)
    {
        // A little off the ground, so that the ground does not shield from it.
        const double Clearance = 5;
        Vector3D origin = place with { Z = place.Z + Clearance };
        Hurt(PlacedBy(owner, place), name, origin, impact.Area, impact.Damage, hurtsOwner: true);
        if (impact.Push is { } push)
        {
            Shove(owner, origin, push, throughWalls: !impact.Area.Occluded);
        }
    }

    // The way from a place to a character; any one for who stands right on it.
    private static Vector3D AwayFrom(Vector3D place, Vector3D feet) =>
        feet.X.Equals(place.X) && feet.Y.Equals(place.Y) ? new Vector3D(1, 0, 0) : new Vector3D(feet.X - place.X, feet.Y - place.Y, 0);
}
