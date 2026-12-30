using Ares.Common.Game.Inventory;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>The ziplines raiders put up in a raid, with a made-up one.</summary>
public sealed class WorldPlacedZiplinesTests
{
    private const string Folder = "/Game/Zipline";

    private static readonly RoundShooter s_owner = new(42, 0, 0, default, false);

    internal static DeployableZiplineDefinition Definition { get; } = new(
        "DA_Item_Rope", $"{Folder}/Item.Item_C", true, 6000, 500, 6000,
        new DeployableZiplineAnchor($"{Folder}/Start.Start_C", 350, new Vector3D(45, 0, 295), new Vector3D(41, 0, 294)),
        new DeployableZiplineAnchor($"{Folder}/End.End_C", 310, new Vector3D(0, 0, 295), new Vector3D(0, 0, 296)),
        $"{Folder}/Line.Line_C", 0.5, 200, []);

    [Fact]
    public void A_zipline_is_put_up_by_one_press()
    {
        HandItemUse use = Assert.IsType<HandItemUse>(HandItemUse.Of(new ItemTraits(999) { Zipline = Definition }));

        Assert.Same(Definition, use.Zipline);
        Assert.Equal((0.0, true, false, 0.0), (use.HoldDuration, use.Consumes, use.PutsDown, use.Cooldown));
        Assert.True(use.Completes(0));
    }

    [Fact]
    public void Its_line_is_there_a_moment_after_the_first_anchor()
    {
        WorldPlacedZiplines ziplines = new(4);
        int index = ziplines.Place(s_owner, Definition, Place(), 10).Index;

        ziplines.Advance(10.4);
        Assert.Equal(PlacedZiplinePhase.Deploying, ziplines.All[index].Phase);
        ziplines.Advance(10.5);
        Assert.Equal(PlacedZiplinePhase.Standing, ziplines.All[index].Phase);
        ziplines.Advance(5000);
        Assert.Equal(PlacedZiplinePhase.Standing, ziplines.All[index].Phase);
    }

    [Fact]
    public void Its_line_runs_from_one_anchor_to_the_other()
    {
        RaidPlacedZipline zipline = new WorldPlacedZiplines(4).Place(s_owner, Definition, Place(), 0);
        ZiplineLine line = zipline.Line;

        // The start of the line is on the side of the near anchor that faces the far one.
        Assert.Equal((41.0, 294.0), (Math.Round(zipline.Start.X, 6), Math.Round(zipline.Start.Z, 6)));
        Assert.Equal((1000.0, 296.0), (Math.Round(zipline.End.X, 6), Math.Round(zipline.End.Z, 6)));
        Assert.Equal((zipline.Start, 200.0), (line.Start, line.ForcedTravelDirectionThresholdHome));
        Assert.Equal(Math.Sqrt((959 * 959) + 4), line.Length, 6);
    }

    [Fact]
    public void One_more_than_clients_can_be_shown_takes_the_oldest_away()
    {
        WorldPlacedZiplines ziplines = new(2);
        for (int at = 0; at < 3; at++)
        {
            ziplines.Place(s_owner, Definition, Place(), at);
        }

        Assert.Equal([true, false, false], ziplines.All.Select(zipline => zipline.Gone));
        Assert.Equal([1, 2], ziplines.Live.Select(zipline => zipline.Index));
    }

    [Fact]
    public void It_goes_with_what_an_anchor_stands_on()
    {
        WorldPlacedZiplines ziplines = new(4);
        ziplines.Place(s_owner, Definition, Place(), 0);
        RaidPlacedZipline second = ziplines.Place(s_owner, Definition, Place(7), 0);

        Assert.Empty(ziplines.DropFrom([6, 8]));
        Assert.Equal([false, false], ziplines.All.Select(zipline => zipline.Gone));
        IReadOnlyList<RaidPlacedZipline> dropped = ziplines.DropFrom([6, 7]);
        Assert.Equal([second.Index], dropped.Select(zipline => zipline.Index));
        Assert.True(dropped[0].Gone);
        Assert.Equal([false, true], ziplines.All.Select(zipline => zipline.Gone));
    }

    [Fact]
    public void Clear_returns_removed_ziplines_with_an_anchor_in_the_area()
    {
        WorldPlacedZiplines ziplines = new(4);
        RaidPlacedZipline first = ziplines.Place(s_owner, Definition, Place(), 0);

        Assert.Empty(ziplines.Clear(point => point.X > 5000));
        IReadOnlyList<RaidPlacedZipline> cleared = ziplines.Clear(point => point.X >= 1000);
        Assert.Equal([first.Index], cleared.Select(zipline => zipline.Index));
        Assert.True(cleared[0].Gone);
        Assert.Empty(ziplines.Live);
    }

    [Fact]
    public void Its_interaction_names_it()
    {
        Assert.Equal((0, 3), (PlacedZiplineBunches.IndexOf(PlacedZiplineBunches.AttachInteraction(0)), PlacedZiplineBunches.IndexOf(PlacedZiplineBunches.AttachInteraction(3))));
        Assert.All([PlacedZiplineBunches.Start(3), PlacedZiplineBunches.End(3), PlacedZiplineBunches.EndPoint(3), PlacedZiplineBunches.Line(3), 0x1000UL],
            other => Assert.Null(PlacedZiplineBunches.IndexOf(other)));
    }

    [Fact]
    public void Each_has_a_channel_for_either_anchor_and_for_its_line()
    {
        ChannelLayout layout = new(4, 10, 5, 3, 12, 2, 4, 2);

        Assert.Equal((layout.Lifts.End, 3 * ChannelLayout.MostPlacedZiplines), (layout.PlacedZiplines.First, layout.PlacedZiplines.Count));
    }

    private static ZiplinePlace Place(params int[] on) => new(new ZiplineSpan(default, new DeployPlacement(new Vector3D(1000, 0, 0), new Rotator(0, 180, 0))), [.. on]);
}
