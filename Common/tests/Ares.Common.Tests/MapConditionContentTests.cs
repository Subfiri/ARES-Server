using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Common.Game.Raids;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>map-conditions.json</c> in a content folder.</summary>
public sealed class MapConditionContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-map-conditions-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_schedule_changes_every_hour_and_leaves_plain_raids_in_between()
    {
        MapConditionSchedule schedule = ShippedContent.Value.MapConditions;

        Assert.Contains(AresContent.MapConditionsFile, AresContent.FileNames);
        Assert.Equal(new MapConditionClock(TimeSpan.FromHours(1), 1, TimeSpan.FromHours(2)), schedule.Clock);
        Assert.Equal(7, schedule.Maps.Count);
        foreach (MapConditionRotations rotations in schedule.Maps.Values)
        {
            Assert.Contains(null, rotations.Regular);
            Assert.Contains("NightRaid", rotations.Names);

            // The client drops the second card of a map when both have the same condition.
            Assert.Empty(rotations.Regular.OfType<string>().Intersect(rotations.Optional.OfType<string>().Concat(rotations.OffRotation)));
            Assert.Empty(rotations.Optional.OfType<string>().Intersect(rotations.OffRotation));
        }
    }

    // Hours of the European servers. The rotation starts an hour later each day, so the hours around midnight, 22:00 UTC, are the same.
    [Theory]
    [InlineData("2026-12-24T14:30Z", "Spaceport", null, "Frigate")]
    [InlineData("2026-12-24T14:30Z", "TheBlueGate", "Spearmint", "Ceasefire")]
    [InlineData("2026-12-24T14:59Z", "TheDam", "ProbeHeist", null)]
    [InlineData("2026-12-24T15:00Z", "TheDam", "Harvester", "NightRaid")]
    [InlineData("2026-12-24T16:00Z", "BuriedCity", null, "Frigate")]
    [InlineData("2026-12-25T21:59Z", "TheDam", "HarvestSeason", null)]
    [InlineData("2026-12-25T22:00Z", "TheDam", "HarvestSeason", null)]
    [InlineData("2026-12-25T23:00Z", "TheDam", "Harvester", "Ceasefire")]
    public void The_shipped_schedule_follows_the_hours_of_the_game(string time, string map, string? regular, string? optional)
    {
        MapConditionSchedule schedule = ShippedContent.Value.MapConditions;
        MapConditionRotations rotations = schedule.Maps[map];
        long turn = schedule.Clock.TurnAt(DateTimeOffset.Parse(time, CultureInfo.InvariantCulture));

        Assert.Equal((regular, optional), (In(rotations.Regular), In(rotations.Optional)));
        return;

        string? In(IReadOnlyList<string?> rotation) => rotation[schedule.Clock.EntryOf(turn, rotation.Count)];
    }

    [Fact]
    public void A_placeholder_takes_no_turns()
    {
        Assert.Equal("ProbeHeist", ShippedContent.Value.MapConditions.Maps["TheDam"].Regular[13]);

        MapConditionSchedule schedule = Changed("\"placeholders\": []", "\"placeholders\": [\"ProbeHeist\"]").MapConditions;

        Assert.DoesNotContain("ProbeHeist", schedule.Maps["TheDam"].Names);
        Assert.Contains("Ceasefire", schedule.Maps["TheDam"].Optional);
    }

    [Fact]
    public void A_file_without_a_daily_shift_repeats_its_lists_by_the_clock_alone()
    {
        MapConditionClock clock = Changed("\"dailyShift\": 1,\n  \"utcOffsetHours\": 2,", "").MapConditions.Clock;

        Assert.Equal(new MapConditionClock(TimeSpan.FromHours(1)), clock);
        Assert.Equal([1, 2, 0], new long[] { 25, 26, 27 }.Select(turn => clock.EntryOf(turn, 3)));
    }

    [Theory]
    [InlineData("\"turnMinutes\": 60", "\"turnMinutes\": 0", "turnMinutes")]
    [InlineData("\"turnMinutes\": 60", "\"turnMinutes\": 10081", "turnMinutes")]
    [InlineData("\"turnMinutes\": 60", "\"turnMinutes\": 7", "dailyShift")]
    [InlineData("\"dailyShift\": 1", "\"dailyShift\": -1", "dailyShift")]
    [InlineData("\"utcOffsetHours\": 2", "\"utcOffsetHours\": 15", "utcOffsetHours")]
    [InlineData("\"stormArcSight\": 0.5", "\"stormArcSight\": 1.5", "stormArcSight")]
    [InlineData("\"stormArcHearing\": 0.5", "\"stormArcHearing\": -1", "stormArcHearing")]
    [InlineData("\"regular\": [null],", "\"regular\": [\" \"],", "MountainCompound")]
    [InlineData("\"offRotation\": [\"NightRaid\"]", "\"offRotation\": [\" \"]", "FrozenTrail")]
    [InlineData("\"regular\": [null],", "\"regular\": [],", "MountainCompound")]
    [InlineData("\"regular\": [null, \"Redirection\"],", "\"regular\": [null, \"Blizzard\"],", "FrozenTrail")]
    [InlineData("\"offRotation\": [\"NightRaid\"]", "\"offRotation\": [\"Redirection\"]", "FrozenTrail")]
    [InlineData("\"offRotation\": [\"NightRaid\"]", "\"offRotation\": [\"Blizzard\"]", "FrozenTrail")]
    [InlineData("\"turnMinutes\": 60", "\"turnMinutes\": 60, \"extra\": 1", "")]
    public void Values_out_of_range_are_refused(string find, string replacement, string message)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => Changed(find, replacement));
        Assert.Contains(AresContent.MapConditionsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Entry_of_rejects_non_positive_rotation_length(int count)
    {
        MapConditionClock clock = new(TimeSpan.FromHours(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.EntryOf(0, count));
    }

    // The shipped content with a change in map-conditions.json.
    private AresContent Changed(string find, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.MapConditionsFile);
        string text = File.ReadAllText(path).ReplaceLineEndings("\n");
        Assert.Contains(find, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(find, replacement, StringComparison.Ordinal));
        return AresContent.Load(_directory);
    }
}
