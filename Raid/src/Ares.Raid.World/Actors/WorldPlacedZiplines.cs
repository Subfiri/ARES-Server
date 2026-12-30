using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What a zipline a raider put up does now.</summary>
public enum PlacedZiplinePhase
{
    /// <summary>Its near anchor stands; the other one and the line are still to come.</summary>
    Deploying,

    /// <summary>It can be ridden.</summary>
    Standing,

    /// <summary>It is gone.</summary>
    Removed,
}

/// <summary>A zipline a raider put up.</summary>
/// <param name="Index">Its index among the raid's ziplines that raiders put up.</param>
/// <param name="Zipline">What it is.</param>
/// <param name="Owner">Who put it up, as they were then.</param>
/// <param name="Place">Where its anchors stand.</param>
/// <param name="PlacedAt">Raid world time it was put up.</param>
public sealed record RaidPlacedZipline(int Index, DeployableZiplineDefinition Zipline, RoundShooter Owner, ZiplinePlace Place, double PlacedAt)
{
    /// <summary>What it does now.</summary>
    public PlacedZiplinePhase Phase { get; init; }

    /// <summary>Whether it is gone.</summary>
    public bool Gone => Phase == PlacedZiplinePhase.Removed;

    /// <summary>Where the line starts: on the near anchor, in world centimetres.</summary>
    public Vector3D Start => ZiplineSite.On(Place.Span.Start, Zipline.Start.LinePoint);

    /// <summary>Where the line ends: on the far anchor.</summary>
    public Vector3D End => ZiplineSite.On(Place.Span.End, Zipline.End.LinePoint);

    /// <summary>The line, for a ride; nothing on it throws riders off.</summary>
    public ZiplineLine Line => ZiplineLine.Between(Start, End, default, [], Zipline.ThresholdHome);
}

/// <summary>The ziplines raiders put up in a raid. Each stays until the raid ends, unless what it stands on goes away. Used on the game loop only.</summary>
/// <param name="most">Most of them that stand at once, which is how many clients can be shown; one more takes the oldest away.</param>
public sealed class WorldPlacedZiplines(int most)
{
    private readonly List<RaidPlacedZipline> _ziplines = [];
    private readonly List<int> _live = [];

    /// <summary>Every zipline raiders put up in the raid by index, including those that are gone.</summary>
    public IReadOnlyList<RaidPlacedZipline> All => _ziplines;

    /// <summary>Those that are not gone, oldest first.</summary>
    public IEnumerable<RaidPlacedZipline> Live => _live.Select(index => _ziplines[index]);

    /// <summary>A raider put a zipline up.</summary>
    /// <param name="owner">The raider.</param>
    /// <param name="definition">What kind of zipline it is.</param>
    /// <param name="place">Where its anchors stand.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The zipline.</returns>
    public RaidPlacedZipline Place(RoundShooter owner, DeployableZiplineDefinition definition, ZiplinePlace place, double world)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(place);
        if (!double.IsFinite(world))
        {
            throw new ArgumentOutOfRangeException(nameof(world), world, "World time must be finite.");
        }

        if (_live.Count >= most && _live.Count > 0)
        {
            Remove(_live[0]);
        }

        RaidPlacedZipline zipline = new(_ziplines.Count, definition, owner, place, world);
        _ziplines.Add(zipline);
        _live.Add(zipline.Index);
        return zipline;
    }

    /// <summary>Gives those their far anchor and their line that were put up long enough ago.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        foreach (int index in _live)
        {
            if (_ziplines[index] is { Phase: PlacedZiplinePhase.Deploying } zipline && world - zipline.PlacedAt >= zipline.Zipline.DeploymentTime)
            {
                _ziplines[index] = zipline with { Phase = PlacedZiplinePhase.Standing };
            }
        }
    }

    /// <summary>Takes those away of which an anchor stood on something that is gone.</summary>
    /// <param name="gone">What is gone.</param>
    /// <returns>The ziplines that were removed.</returns>
    public IReadOnlyList<RaidPlacedZipline> DropFrom(IReadOnlyList<int> gone)
    {
        ArgumentNullException.ThrowIfNull(gone);
        List<RaidPlacedZipline> removed = [];
        foreach (int index in (int[])[.. _live.Where(index => _ziplines[index].Place.On.Any(gone.Contains))])
        {
            Remove(index);
            removed.Add(_ziplines[index]);
        }

        return removed;
    }

    /// <summary>Takes away those of which an anchor stands in an area.</summary>
    /// <param name="within">Whether a place is in it.</param>
    /// <returns>The ziplines that were removed.</returns>
    public IReadOnlyList<RaidPlacedZipline> Clear(Func<Vector3D, bool> within)
    {
        ArgumentNullException.ThrowIfNull(within);
        List<RaidPlacedZipline> removed = [];
        foreach (int index in (int[])[.. _live.Where(index => within(_ziplines[index].Place.Span.Start.Location) || within(_ziplines[index].Place.Span.End.Location))])
        {
            Remove(index);
            removed.Add(_ziplines[index]);
        }

        return removed;
    }

    private void Remove(int index)
    {
        _ziplines[index] = _ziplines[index] with { Phase = PlacedZiplinePhase.Removed };
        _ = _live.Remove(index);
    }
}
