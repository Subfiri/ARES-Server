using Ares.Common.Game.Content;
using Ares.Common.Game.Players;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>downed-flare.json</c> in a content folder, and the flight it describes.</summary>
public sealed class DownedFlareContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-downed-flare-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_flight_climbs_about_349_metres_and_falls_to_about_53_metres_at_the_end_of_its_lifetime()
    {
        Assert.Contains(AresContent.DownedFlareFile, AresContent.FileNames);
        DownedFlareFlight flight = ShippedContent.Value.DownedFlare;
        Assert.Equal((40.3, 30.0, 0.25, 2000.0, 3300.0, 999.0),
            (flight.LifetimeSeconds, flight.UpdatesPerSecond, flight.SampleSeconds, flight.MinPeakSideSpeed, flight.MaxPeakSideSpeed, flight.FallSpeed));
        Assert.Null(flight.CullDistance);

        // Heights of the flight at 1, 6, 9.5, 20 and 40.3 seconds, within a metre.
        (double Seconds, double Height)[] expected = [(1, 2832), (6, 24486), (9.5, 34918), (20, 25557), (40.3, 5312)];
        Assert.All(expected, sample => Assert.InRange(flight.Height(sample.Seconds), sample.Height - 100, sample.Height + 100));
        Assert.InRange(flight.Apex, 34900, 35000);

        // No drift before the last 1.5 seconds of rocket fuel; the peak sideways speed at the end of the fuel; none in the fall.
        Assert.Equal(0, flight.SideDistanceShare(6.25));
        Assert.Equal(1, flight.SideSpeedShare(8));
        Assert.Equal((0.0, -999.0), (flight.SideSpeedShare(30), flight.VerticalSpeed(30)));
        // A flare drifting at a peak of 3263 cm/s ends about 65 metres away.
        Assert.InRange(3263 * flight.SideDistanceShare(40.3), 6400, 6600);
    }

    [Fact]
    public void A_cull_distance_loads_when_set()
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.DownedFlareFile);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"cullDistance\": null", "\"cullDistance\": 173205", StringComparison.Ordinal));

        Assert.Equal(173205, AresContent.Load(_directory).DownedFlare.CullDistance);
    }

    [Fact]
    public void The_flight_reaches_a_ceiling_height_once_and_never_one_above_its_apex()
    {
        DownedFlareFlight flight = new(10, 30, 1, [100, 100, -100], [0, 0, 0], 0, 0, 50);

        // The climb peaks between samples, where its speed crosses zero.
        Assert.Equal(125, flight.Apex, 6);
        Assert.Equal(0.5, flight.TimeAtHeight(50)!.Value, 6);
        Assert.Equal(1.5 - Math.Sqrt(0.05), flight.TimeAtHeight(120)!.Value, 6);
        Assert.Equal(1.5, flight.TimeAtHeight(125)!.Value, 6);
        Assert.Equal(0, flight.TimeAtHeight(0));
        Assert.Null(flight.TimeAtHeight(150));
        // After the samples it falls at the fall speed.
        Assert.Equal(100 - 50, flight.Height(3), 6);
        Assert.Equal(-50, flight.VerticalSpeed(3));
    }

    [Theory]
    [InlineData("\"lifetimeSeconds\": 40.3", "\"lifetimeSeconds\": 0", "lifetimeSeconds")]
    [InlineData("\"updatesPerSecond\": 30", "\"updatesPerSecond\": -1", "updatesPerSecond")]
    [InlineData("\"sideSpeedShares\": [", "\"sideSpeedShares\": [0, ", "as many")]
    [InlineData("\"sideSpeedShares\": [", "\"sideSpeedShares\": [1.5, ", "")]
    [InlineData("\"min\": 2000", "\"min\": 4000", "min at most max")]
    [InlineData("\"fallSpeed\": 999", "\"fallSpeed\": -1", "fallSpeed")]
    [InlineData("\"fallSpeed\": 999", "\"fallSpeed\": 999, \"extra\": 1", "")]
    [InlineData("\"cullDistance\": null", "\"cullDistance\": 0", "cullDistance")]
    public void A_flight_out_of_range_or_incomplete_is_refused(string find, string replacement, string message)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.DownedFlareFile);
        string text = File.ReadAllText(path);
        Assert.Contains(find, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(find, replacement, StringComparison.Ordinal));

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.DownedFlareFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_document_or_invalid_callback_is_refused()
    {
        DownedFlareDocument valid = new(1, 1, 1, [0, 0], [0, 0], new DownedFlareRangeDocument(0, 0), 0, null);
        Assert.Throws<ArgumentNullException>(() => DownedFlareContent.Flight(null!, message => new AresContentException(message)));
        Assert.Throws<ArgumentNullException>(() => DownedFlareContent.Flight(valid, null!));
    }
}
