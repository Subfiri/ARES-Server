using Ares.Raid.World.Actors;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The consoles of the Hidden Bunker over time, on a made-up map.</summary>
public sealed class BunkerDownloadStatesTests
{
    private const string Layer = "Bunker";
    private const long Player = 42;
    private const long Squadmate = 43;
    private const long Stranger = 50;

    /// <summary>Two consoles whose downloads take 60 seconds.</summary>
    internal static BunkerDownloads Downloads { get; } = new(
        new BunkerInteraction(StandardInteractionType.Hold, 3, 0.5, null),
        new BunkerInteraction(StandardInteractionType.Hold, 1, 0.5, null),
        DownloadSeconds: 60,
        RetrieveSeconds: 30,
        RebootAfterRetrievalSeconds: 240,
        RebootAfterFailureSeconds: 90,
        NoiseSeconds: 45,
        "Table",
        EnemyCooldownSeconds: 120,
        [.. Enumerable.Range(0, 2).Select(index => new BunkerDownloadPoint("/Game/Map/Cell", $"Console_{index}", default, default, 600, default, default))]);

    private bool _attended = true;

    [Fact]
    public void Only_a_raid_with_the_conditions_layer_has_the_consoles()
    {
        Assert.Null(BunkerDownloadStates.Of(null, [Layer], _ => true));
        Assert.Null(BunkerDownloadStates.Of(Bunker(), ["Other"], _ => true));
        Assert.Equal(2, BunkerDownloadStates.Of(Bunker(), [Layer], _ => true)!.Consoles.Count);
    }

    [Fact]
    public void A_download_takes_its_time_and_its_data_is_then_retrieved()
    {
        BunkerDownloadStates consoles = Raid();
        Assert.False(Use(consoles, BunkerDownloadRole.Retrieve, Player, 100));
        Assert.True(Use(consoles, BunkerDownloadRole.Start, Player, 100));
        Assert.False(Use(consoles, BunkerDownloadRole.Start, Stranger, 101));
        consoles.Advance(103.4);
        Assert.Equal(BunkerDownloadState.Idle, consoles.Consoles[0].State);
        consoles.Advance(103.6);
        Assert.Equal(new BunkerConsole(BunkerDownloadState.Download, 103.5), consoles.Consoles[0]);
        Assert.True(consoles.TryTakeCall(out BunkerCall call));
        Assert.Equal(new BunkerCall(0, Player), call);
        Assert.False(consoles.TryTakeCall(out _));

        consoles.Advance(163.6);
        Assert.Equal(new BunkerConsole(BunkerDownloadState.RetrieveData, 163.5), consoles.Consoles[0]);
        Assert.True(Use(consoles, BunkerDownloadRole.Retrieve, Player, 170));
        consoles.Advance(171.6);
        Assert.Equal(new BunkerConsole(BunkerDownloadState.Reboot, 171.5, Retrieved: true), consoles.Consoles[0]);
        Assert.Equal((0, Player), Assert.Single(consoles.Retrieved));
        consoles.Advance(411.4);
        Assert.Equal(BunkerDownloadState.Reboot, consoles.Consoles[0].State);
        consoles.Advance(411.6);
        Assert.Equal(new BunkerConsole(BunkerDownloadState.Idle, 411.5), consoles.Consoles[0]);
        Assert.Equal(new BunkerConsole(BunkerDownloadState.Idle, 0), consoles.Consoles[1]);
    }

    [Fact]
    public void A_squad_retrieves_a_consoles_data_once()
    {
        BunkerDownloadStates consoles = Raid();
        Download(consoles, Player, 100);
        Assert.True(Use(consoles, BunkerDownloadRole.Retrieve, Player, 170));
        consoles.Advance(500);

        Assert.False(consoles.Usable(0, BunkerDownloadRole.Start, Player));
        Assert.False(consoles.Hold(0, BunkerDownloadRole.Start, new BunkerDownloadHold(Squadmate, Player, 500)));
        Assert.True(consoles.Usable(1, BunkerDownloadRole.Start, Player));

        // Another squad's download is not theirs to retrieve either.
        Download(consoles, Stranger, 500);
        Assert.False(Use(consoles, BunkerDownloadRole.Retrieve, Player, 570));
        Assert.True(Use(consoles, BunkerDownloadRole.Retrieve, Stranger, 570));
    }

    [Fact]
    public void Anyone_can_retrieve_a_finished_download()
    {
        BunkerDownloadStates consoles = Raid();
        Download(consoles, Player, 100);
        Assert.True(Use(consoles, BunkerDownloadRole.Retrieve, Stranger, 170));
        consoles.Advance(172);
        Assert.Equal((0, Stranger), Assert.Single(consoles.Retrieved));
    }

    [Fact]
    public void Downloads_that_keep_failing_bring_arcs_only_once_per_cooldown()
    {
        BunkerDownloadStates consoles = Raid();
        Assert.Equal([true, false, true, false], new[] { 100.0, 200, 300, 400 }.Select(Fail));
        return;

        // Starts a download that fails at once, 100 seconds after the last one; says whether it brought ARCs.
        bool Fail(double at)
        {
            Assert.True(Use(consoles, BunkerDownloadRole.Start, Player, at));
            consoles.Advance(at + 3.5);
            _attended = false;
            consoles.Advance(at + 4);
            Assert.Equal(BunkerDownloadState.Reboot, consoles.Consoles[0].State);
            _attended = true;
            consoles.Advance(at + 99);
            bool called = consoles.TryTakeCall(out _);
            Assert.False(consoles.TryTakeCall(out _));
            return called;
        }
    }

    [Fact]
    public void A_download_nobody_stays_near_fails()
    {
        BunkerDownloadStates consoles = Raid();
        Assert.True(Use(consoles, BunkerDownloadRole.Start, Player, 100));
        consoles.Advance(110);
        _attended = false;
        consoles.Advance(120);
        Assert.Equal(new BunkerConsole(BunkerDownloadState.Reboot, 120), consoles.Consoles[0]);
        consoles.Advance(209);
        Assert.Equal(BunkerDownloadState.Reboot, consoles.Consoles[0].State);
        consoles.Advance(210);
        Assert.True(consoles.Usable(0, BunkerDownloadRole.Start, Player));
        Assert.Empty(consoles.Retrieved);
    }

    [Fact]
    public void Data_nobody_retrieves_is_lost_but_a_hold_in_time_still_gets_it()
    {
        BunkerDownloadStates lost = Raid();
        Download(lost, Player, 100);
        lost.Advance(193.6);
        Assert.Equal(new BunkerConsole(BunkerDownloadState.Reboot, 193.5), lost.Consoles[0]);

        BunkerDownloadStates late = Raid();
        Download(late, Player, 100);
        late.Advance(193);
        Assert.True(Use(late, BunkerDownloadRole.Retrieve, Player, 193));
        late.Advance(194);
        Assert.Equal(CurrentInteractionState.Ongoing, late.Consoles[0].Interaction(BunkerDownloadRole.Retrieve));
        late.Advance(195);
        Assert.True(late.Consoles[0].Retrieved);
    }

    [Fact]
    public void Letting_go_leaves_the_console_usable()
    {
        BunkerDownloadStates consoles = Raid();
        Assert.True(Use(consoles, BunkerDownloadRole.Start, Player, 100));
        Assert.False(consoles.Release(Stranger));
        Assert.True(consoles.Release(Player));
        consoles.Advance(110);
        Assert.True(consoles.Usable(0, BunkerDownloadRole.Start, Player));
    }

    [Fact]
    public void Arcs_hear_a_download_until_its_noise_ends()
    {
        BunkerDownloadStates consoles = Raid();
        Assert.False(consoles.Loud(0, 100));
        Assert.True(Use(consoles, BunkerDownloadRole.Start, Player, 100));
        consoles.Advance(104);
        Assert.Equal((true, true, false, false), (consoles.Loud(0, 104), consoles.Loud(0, 148), consoles.Loud(0, 149), consoles.Loud(1, 104)));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_are_ignored(double badTime)
    {
        BunkerDownloadStates consoles = Raid();
        Assert.False(Use(consoles, BunkerDownloadRole.Start, Player, badTime));
        Assert.Null(consoles.Consoles[0].Hold);
        Assert.Equal(CurrentInteractionState.Idle, consoles.Consoles[0].Interaction(BunkerDownloadRole.Start));

        Assert.True(Use(consoles, BunkerDownloadRole.Start, Player, 100));
        consoles.Advance(badTime);
        Assert.Equal(BunkerDownloadState.Idle, consoles.Consoles[0].State);
        Assert.NotNull(consoles.Consoles[0].Hold);

        consoles.Advance(104);
        Assert.Equal(BunkerDownloadState.Download, consoles.Consoles[0].State);
        Assert.False(consoles.Loud(0, badTime));
        Assert.True(consoles.Loud(0, 104));
    }

    private static HiddenBunker Bunker() => new(Layer, new BunkerRelay("", "", 4, "", ""), default, 40, default, new BunkerWaves(1, 0, "Table", default), [], Downloads);

    private static bool Use(BunkerDownloadStates consoles, BunkerDownloadRole role, long player, double at) =>
        consoles.Hold(0, role, new BunkerDownloadHold(player, player, at));

    // A download of the first console, up to its data.
    private static void Download(BunkerDownloadStates consoles, long player, double at)
    {
        Assert.True(Use(consoles, BunkerDownloadRole.Start, player, at));
        consoles.Advance(at + 64);
        Assert.Equal(BunkerDownloadState.RetrieveData, consoles.Consoles[0].State);
    }

    private BunkerDownloadStates Raid() => BunkerDownloadStates.Of(Bunker(), [Layer], _ => _attended)!;
}
