using Ares.Host.Services.Inventory;

namespace Ares.Host.Tests;

/// <summary>
/// Synthetic unit tests for <see cref="EnvoyRotation"/> boundary validation and
/// <see cref="InventoryRules.AfterRaid"/> non-finite/negative duration guards.
/// </summary>
public sealed class RotationAndScrappyGuardTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-rotation-scrappy-" + Guid.NewGuid().ToString("N"));
    private readonly InventoryCatalog _catalog;
    private readonly InventoryRules _rules;

    public RotationAndScrappyGuardTests()
    {
        _catalog = SyntheticHost.Catalog(_directory);
        _rules = new InventoryRules(_catalog);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    public void EnvoyRotation_rejects_non_positive_period(int days)
    {
        EnvoyRotation rotation = new(EnvoyRotation.DefaultStart, TimeSpan.FromDays(days));

        Assert.Throws<ArgumentOutOfRangeException>(() => rotation.Window(EnvoyRotation.DefaultStart));
        Assert.Throws<ArgumentOutOfRangeException>(() => rotation.WindowStart(0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void EnvoyRotation_Week_rejects_non_positive_week_count(int weeks)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EnvoyRotation.Week(0, weeks));
    }

    [Fact]
    public void EnvoyRotation_wraps_positive_and_negative_windows()
    {
        EnvoyRotation rotation = EnvoyRotation.Default;

        Assert.Equal(0, rotation.Window(EnvoyRotation.DefaultStart));
        Assert.Equal(-1, rotation.Window(EnvoyRotation.DefaultStart.AddSeconds(-1)));
        Assert.Equal(1, rotation.Window(EnvoyRotation.DefaultStart.AddDays(7)));
        Assert.Equal(2, EnvoyRotation.Week(-1, 3));
        Assert.Equal(0, EnvoyRotation.Week(3, 3));
        Assert.Equal(EnvoyRotation.DefaultStart.AddDays(7).ToUnixTimeSeconds(), rotation.WindowStart(1));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-10.0)]
    public void AfterRaid_ignores_non_finite_or_negative_durations(double invalidSeconds)
    {
        PlayerScrappy initial = new(_catalog.Scrappy.Levels[0], [],
            [new ScrappyFood("food-1", SyntheticHost.ScrappyFoodId, 100, Eaten: false)]);

        PlayerScrappy after = _rules.AfterRaid(initial, invalidSeconds, extracted: true, now: 200);

        Assert.Equal(initial, after);
    }

    [Fact]
    public void AfterRaid_records_find_and_eats_oldest_food_for_valid_extracted_raid()
    {
        PlayerScrappy initial = new(_catalog.Scrappy.Levels[0], [],
            [new ScrappyFood("food-1", SyntheticHost.ScrappyFoodId, 100, Eaten: false)]);

        PlayerScrappy after = _rules.AfterRaid(initial, seconds: 60, extracted: true, now: 200);

        Assert.Single(after.Finds);
        Assert.Equal(1, after.Finds[0].Rounds);
        Assert.True(Assert.Single(after.Food).Eaten);
    }

    [Fact]
    public void AfterRaid_does_not_add_find_when_scrappy_is_full()
    {
        PlayerScrappy full = new(_catalog.Scrappy.Levels[0],
            [new ScrappyFind(SyntheticHost.ScrappyFindId, _catalog.Scrappy.StoredRounds, 100)],
            [new ScrappyFood("food-1", SyntheticHost.ScrappyFoodId, 100, Eaten: false)]);

        PlayerScrappy after = _rules.AfterRaid(full, seconds: 60, extracted: true, now: 200);

        Assert.Equal(full, after);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
