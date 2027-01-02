using Ares.Common.Game.Content;
using Ares.Common.Game.Events;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>events.json</c> in a content folder.</summary>
public sealed class EventContentTests : IDisposable
{
    private const long Pass = 105471473;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-events-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_event_leaves_its_pass_and_projects_their_dates()
    {
        AresContent content = ShippedContent.Value;

        Assert.Equal(2, content.Events.All.Count);
        LiveEvent live = content.Events.All[0];
        LiveEvent expeditions = content.Events.All[1];

        Assert.Equal(("Expeditions", LiveEventStates.Off), (expeditions.Name, expeditions.State));
        Assert.Equal(expeditions.Projects, content.Projects.All.Where(project => project.IsExpedition).Select(project => project.Id));
        Assert.Equal(("Flickering Flames", LiveEventStates.Dates, null, null), (live.Name, live.State, live.StartAt, live.EndAt));
        Assert.Equal(["Flickering Flames"], content.RewardPasses.Passes.Where(pass => live.RewardPasses.Contains(pass.BattlePassId)).Select(pass => pass.Name));
        Assert.Equal(live.Projects, content.Projects.All.Where(project => project.Description.ProjectType == "SEASONAL").Select(project => project.Id));
    }

    [Fact]
    public void An_event_is_on_by_its_dates_or_by_hand()
    {
        LiveEvent live = new("Party", LiveEventStates.Dates, [], []);
        EventDates own = new(2_000_000_000, 2_100_000_000);

        Assert.Equal(own, live.Dates(own, LiveEventStates.Dates, 0));
        Assert.Equal(new EventDates(5, 2_100_000_000), (live with { StartAt = 5 }).Dates(own, LiveEventStates.Dates, 0));
        Assert.Equal(new EventDates(5, 9), (live with { StartAt = 5, EndAt = 9 }).Dates(own, LiveEventStates.Dates, 0));

        // By hand the game reads 30 days left all of today, 2030-03-17, and all of tomorrow.
        const long Today = 1_899_936_000;
        Assert.Equal(new EventDates(Today, Today + (31 * 86_400)), live.Dates(own, LiveEventStates.On, Today));
        Assert.Equal(new EventDates(Today, Today + (31 * 86_400)), live.Dates(own, LiveEventStates.On, Today + 86_399));
        Assert.Equal(new EventDates(Today + 86_400, Today + (32 * 86_400)), live.Dates(own, LiveEventStates.On, Today + 86_400));
        Assert.All([Today + 1, Today + 43_200, Today + 86_399, Today + 86_401], now => Assert.Equal(LiveEvent.DaysLeft, (live.Dates(own, LiveEventStates.On, now).EndAt - now) / 86_400));

        // For five days it reads five days all of today, and it is over at the end of the fifth day after.
        long until = LiveEvent.EndAfter(5, Today + 80_000);
        Assert.Equal((Today + (6 * 86_400), 5), (until, (until - Today - 86_399) / 86_400));
        Assert.Equal(new EventDates(Today, until), live.Dates(own, LiveEventStates.On, Today, until));
        Assert.Equal(until, live.Dates(own, LiveEventStates.On, Today + (90 * 86_400), until).EndAt);
        Assert.Equal(5, live.Dates(own with { StartAt = 5 }, LiveEventStates.On, Today).StartAt);
        Assert.True((live with { StartAt = 5 }).Dates(own, LiveEventStates.Off, 1_900_000_000).EndAt < 1_900_000_000);
    }

    [Fact]
    public void A_contradictory_file_is_refused()
    {
        LiveEvent live = new("Party", LiveEventStates.Dates, [Pass], []);
        Refused("without a name", live with { Name = " " });
        Refused("event Party twice", live, live with { Name = "party", RewardPasses = [] });
        Refused($"pass {Pass} twice", live, live with { Name = "Other" });
        Refused("project 181704948 twice", live with { Projects = [181704948, 181704948] });
        Refused("unknown state never (known: dates, on, off)", live with { State = "never" });
        Refused("must end after it starts", live with { StartAt = 9, EndAt = 9 });
        Refused("must end after it starts", live with { EndAt = 9 });
    }

    [Fact]
    public void An_event_may_name_a_pass_the_operator_took_out()
    {
        ShippedContent.CopyTo(_directory);
        TestRewardPasses.Write(_directory, "points");

        Assert.Equal([Pass], AresContent.Load(_directory).Events.All[0].RewardPasses);
    }

    private void Refused(string problem, params IReadOnlyList<LiveEvent> events)
    {
        ShippedContent.CopyTo(_directory);
        TestEvents.Write(_directory, events);
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.EventsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }
}
