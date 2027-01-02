using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Defibrillator bleed pause, downed interaction suppression, medic hold, and mid-use cancellation.</summary>
public sealed class DefibLifecycleTests
{
    private const double Precision = 1e-6;

    [Fact]
    public void Defib_pauses_bleed_suppresses_prompts_and_resumes_everything_when_broken_off_halfway()
    {
        (PlayerVitals victim, double[] clock) = DownedVitals();
        double bleedPeriod = SyntheticGameData.Create().PlayerDowned.BleedEffect.Period;

        // Let one bleed tick run so we know bleeding is active before the defib starts.
        clock[0] += bleedPeriod;
        victim.Advance(clock[0]);
        double healthBeforeDefib = victim.DbnoHealth;
        Assert.True(healthBeforeDefib < victim.DbnoMaxHealth);

        // Start defib: bleed pauses, downed prompts turn off, manual revive & knockout are rejected, victim is held.
        victim.SetDefibInProgress(true);
        Assert.True(victim.DefibInProgress);
        Assert.True(victim.HeldInPlace);
        Assert.Equal(DownedInteractionStates.Disabled, DownedInteractionStates.Of(victim));
        Assert.False(victim.StartRevive(42, 10));
        Assert.False(victim.StartKnockout(42));

        // Advance time across several bleed periods while defib is active: no health is lost.
        clock[0] += bleedPeriod * 5;
        victim.Advance(clock[0]);
        Assert.Equal(healthBeforeDefib, victim.DbnoHealth, Precision);

        // Break off halfway: bleed resumes, prompts return to Idle, manual revive & knockout work again, hold clears.
        victim.SetDefibInProgress(false);
        Assert.False(victim.DefibInProgress);
        Assert.False(victim.HeldInPlace);
        Assert.Equal(new DownedInteractionStates(CurrentInteractionState.Idle, CurrentInteractionState.Idle, CurrentInteractionState.Disabled),
            DownedInteractionStates.Of(victim));

        clock[0] += bleedPeriod * 2;
        victim.Advance(clock[0]);
        Assert.True(victim.DbnoHealth < healthBeforeDefib);

        Assert.True(victim.StartRevive(42, 10));
        victim.InterruptRevive(42);
        Assert.True(victim.StartKnockout(42));
    }

    [Fact]
    public void Standing_medic_is_held_in_place_while_using_defib_and_released_on_cancel_or_down()
    {
        (PlayerVitals medic, _) = StandingVitals();

        Assert.False(medic.DefibUsing);
        Assert.False(medic.HeldInPlace);

        medic.SetDefibUsing(true);
        Assert.True(medic.DefibUsing);
        Assert.True(medic.HeldInPlace);

        medic.SetDefibUsing(false);
        Assert.False(medic.DefibUsing);
        Assert.False(medic.HeldInPlace);

        // Going down clears DefibUsing and stops holding the medic as a standing defib user.
        medic.SetDefibUsing(true);
        Assert.True(medic.Down());
        Assert.False(medic.DefibUsing);
        Assert.False(medic.HeldInPlace);
    }

    private static readonly Lazy<RaidItems> s_items = new(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), $"ares-defib-test-{Guid.NewGuid():N}");
        try
        {
            ShippedContent.CopyTo(directory);
            File.WriteAllText(Path.Combine(directory, Ares.Common.Game.Content.AresContent.QualityLevelsFile), "{}");
            Ares.Common.Game.Content.AresContent content = Ares.Common.Game.Content.AresContent.Load(directory);
            SyntheticGameData builder = new();
            HashSet<string> existing = [.. SyntheticGameData.Create().Items.All.Select(item => item.TechnicalName)];
            foreach (string technicalName in Ares.Structs.Backend.Progression.ItemTechnicalNames.All)
            {
                if (existing.Add(technicalName))
                {
                    builder.AddItem(technicalName);
                }
            }

            List<string> extraCurrencies = [.. content.Workshop.Currencies.Concat(content.Feats.Currencies).Concat(content.RewardPasses.Currencies)
                .Distinct(StringComparer.Ordinal).Where(name => existing.Add(name))];
            foreach (string currency in extraCurrencies)
            {
                builder.AddItem(currency, item => item with { Category = Ares.Structs.Game.Inventory.ItemCategory.Currency });
            }

            builder.With(data => data with
            {
                MenuCurrency =
                [
                    .. data.MenuCurrency,
                    .. extraCurrencies.Select(name =>
                    {
                        Ares.Structs.Game.Inventory.ItemDefinition item = data.UsableItems.First(candidate => string.Equals(candidate.TechnicalName, name, StringComparison.Ordinal));
                        return new Ares.Structs.Backend.Progression.MenuItem(item.TechnicalName, new Ares.Structs.Backend.Progression.ItemDescription(item.AssetId, item.ItemType, item.MaxStack, item.Stackable, item.Unique, [], []));
                    }),
                ],
            });

            return new RaidItems(builder.Build(), content);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    });

    private static (PlayerVitals Vitals, double[] Clock) StandingVitals()
    {
        double[] clock = [10.0];
        GameDataSet data = SyntheticGameData.Create();
        PlayerLoadout loadout = new(1, 1, []);
        RaidInventory inventory = new(s_items.Value, loadout);
        PlayerVitals vitals = new(new PlayerBaseVitals(100, 100), new PlayerDamageRules(true, 1, 1, 0.13, 0.4), inventory,
            data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        return (vitals, clock);
    }

    private static (PlayerVitals Vitals, double[] Clock) DownedVitals()
    {
        (PlayerVitals vitals, double[] clock) = StandingVitals();
        Assert.True(vitals.Down());
        return (vitals, clock);
    }
}
