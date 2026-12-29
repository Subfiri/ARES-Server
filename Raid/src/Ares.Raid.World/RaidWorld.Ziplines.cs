using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World;

/// <content>The ziplines raiders ride: those the map places, those its launchers shoot out, and those raiders put up.</content>
public sealed partial class RaidWorld
{
    // How thick the way is that has to be free of ARCs, in centimetres.
    private const double CableThickness = 1;

    /// <summary>The map's rideable ziplines.</summary>
    public ZiplineCatalog Ziplines { get; }

    /// <summary>The zipline launchers of the raid, or null in a raid without any. Advanced on the game loop only.</summary>
    public ZiplineLauncherStates? Launchers { get; }

    /// <summary>How clients get the launchers and their lines, or null on a map without any.</summary>
    public ZiplineLauncherCatalog? LauncherCatalog { get; }

    /// <summary>The ziplines raiders put up. Used on the game loop only.</summary>
    public WorldPlacedZiplines PlacedZiplines { get; }

    /// <summary>What clients are sent about the ziplines raiders put up.</summary>
    public PlacedZiplineBunches PlacedZiplineBunches { get; }

    // Sets up a zipline a raider put up.
    internal void PutDown(RaidPlayer player, PutUpZipline placed, double now) =>
        _ = PlacedZiplines.Place(PlacedBy(player.Id, placed.Place.Span.Start.Location), placed.Zipline, placed.Place, WorldSeconds(now));

    // The zipline a raider put up that a client names by the interaction that attaches to it.
    internal RaidPlacedZipline? PlacedZiplineOf(ulong interaction) =>
        PlacedZiplineBunches.IndexOf(interaction) is { } index && index < PlacedZiplines.All.Count ? PlacedZiplines.All[index] : null;

    // Whether an ARC is between two places.
    private bool ArcBetween(Vector3D from, Vector3D to)
    {
        return Arcs.Bodies.Any(body => body.Hull is { } hull ? hull.Meet(from, to, CableThickness) is not null : Away(body) < body.Radius);

        // How far the middle of an ARC is from the nearest point between the places.
        double Away(ArcBlastBody body)
        {
            Double3 start = Double3.From(from);
            Double3 way = Double3.From(to) - start;
            Double3 middle = Double3.From(body.Centre) - start;
            double along = way.LengthSquared() > 0 ? Math.Clamp(Double3.Dot(middle, way) / way.LengthSquared(), 0, 1) : 0;
            return (middle - (way * along)).Length();
        }
    }
}
