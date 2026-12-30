using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Ares.Common.Game;
using Ares.Common.Game.Players;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for extraction shutdown, cold exposure, and extraction button bounds guards (no game data required).</summary>
public sealed class CoreMechanicsBatch14Tests
{
    private static PlayerVitals SyntheticVitals() => new(
        new PlayerBaseVitals(100, 100),
        new PlayerDamageRules(Lethal: true, HealthFloor: 0, DamageMultiplier: 1, HeadTop: 0.2, LegsBottom: 0.3),
        (RaidInventory)RuntimeHelpers.GetUninitializedObject(typeof(RaidInventory)));

    private static ExtractionPointModel SyntheticModel(int buttonCount = 1)
    {
        ImmutableArray<ExtractionButton> buttons =
        [
            .. Enumerable.Range(0, buttonCount).Select(index => new ExtractionButton(
                $"Button_{index}",
                index == 0 ? ExtractionButtonRole.Summon : ExtractionButtonRole.Descend,
                "BP_ExtractionButton",
                StandardInteractionType.Hold,
                HoldSeconds: 2.0,
                AlignmentSeconds: 1.5,
                AnimationContainer: null)),
        ];

        return new ExtractionPointModel(
            ExtractionPointKind.Elevator,
            "Extraction.Type.Elevator",
            "/Game/Synthetic/ExtractionSettings",
            new ExtractionSettings(SummonHoldSeconds: 3.0, ExtractionHoldSeconds: 2.5),
            new Vector3D(100, 100, 100),
            new Vector3D(0, 0, 0),
            new Rotator(0, 0, 0),
            NoHoldStartedTime: -1,
            NoExtractionStartedTime: -1,
            DoorsSeconds: 4.0,
            ArrivalSeconds: 10.0,
            Fan: null,
            Buttons: buttons);
    }

    private static ExtractionPoint SyntheticPoint(int index = 0)
    {
        ExtractionPointModel model = SyntheticModel(buttonCount: 2);
        return new ExtractionPoint(
            index,
            (ulong)(index + 1),
            [10UL, 11UL],
            [0UL, 0UL],
            new ExtractionPointPlacement(
                ExtractionPointKind.Elevator,
                "/Game/Synthetic/Cell",
                $"Extraction_{index}",
                "/Game/Synthetic/ExtractionData",
                "Title",
                "Desc",
                "Dialogue",
                new Vector3D(0, 0, 0),
                new Rotator(0, 0, 0)),
            model);
    }

    [Fact]
    public void ExtractionPointShutdowns_ignores_non_finite_time_inputs()
    {
        ExtractionPoint point = SyntheticPoint();
        RaidSettings settings = new(5000, 60, 10, RaidSettings.DefaultExploitTrapResetSeconds, 30);
        ExtractionStates states = new([point], settings);
        RoundConfiguration round = new(
            "Round",
            "/Game/Synthetic/Round",
            "Round",
            1,
            false,
            new GameplayTagQuery([], []),
            new GameplayTagQuery([], []),
            [],
            [])
        {
            MaxSessionLength = 1800,
            GracePeriod = 60,
        };
        RaidTimer timer = new(round);
        ExtractionPointShutdowns shutdowns = new([point], states, timer, firstShutdown: 100, seed: 42);

        shutdowns.Advance(double.NaN, 100);
        shutdowns.Advance(0, double.PositiveInfinity);
        Assert.False(shutdowns.Over);
        Assert.Null(states.Get(point.Index).ShutAt);

        Assert.Null(shutdowns.Warning(double.NaN, 50));
        Assert.Null(shutdowns.Warning(100, double.NegativeInfinity));

        shutdowns.Advance(0, 100);
        Assert.True(shutdowns.Over);
        Assert.Null(shutdowns.OverFor(double.NaN));
        Assert.Equal(0, shutdowns.OverFor(90));
        Assert.Equal(15, shutdowns.OverFor(115));
    }

    [Fact]
    public void PlayerCold_guards_non_finite_spawn_time_and_non_positive_period()
    {
        ColdExposure exposure = new(CoolSeconds: 10, WarmSeconds: 10, SnowSeconds: 10, SnowMeltSeconds: 10, SnowWetnessPoint: 0.5, GraceSeconds: 0, FreezingTemperature: 0.5);
        GameplayEffectDefinition zeroPeriodDef = FreezingEffect.MapCondition.Definition with { Period = 0 };
        FreezingEffect zeroPeriodEffect = FreezingEffect.MapCondition with { Definition = zeroPeriodDef };
        PlayerCold cold = new(exposure, SyntheticVitals(), zeroPeriodEffect, indoors: false);

        Assert.Equal(0, cold.Advance(indoors: false, spawnedAt: double.NaN, now: 10));
        Assert.True(double.IsFinite(cold.Levels.Temperature));

        Assert.Equal(0, cold.Advance(indoors: false, spawnedAt: 0, now: 20));
        Assert.True(cold.Levels.Temperature < exposure.FreezingTemperature);
        Assert.Null(cold.FreezingSince);

        Assert.Equal(0, cold.Advance(indoors: true, spawnedAt: 0, now: 30));
        Assert.Null(cold.FreezingSince);
    }

    [Fact]
    public void ExtractionCall_and_ExtractionDescent_reject_out_of_range_button_index()
    {
        ExtractionPointModel model = SyntheticModel(buttonCount: 1);

        ExtractionCall badNegCall = new(Button: -1, Player: 1, PressedAt: 10);
        ExtractionCall badHighCall = new(Button: 1, Player: 1, PressedAt: 10);
        Assert.Throws<ArgumentOutOfRangeException>(() => badNegCall.EndsAt(model));
        Assert.Throws<ArgumentOutOfRangeException>(() => badHighCall.EndsAt(model));

        ExtractionCall validCall = new(Button: 0, Player: 1, PressedAt: 10);
        Assert.Equal(14.5, validCall.EndsAt(model));

        ExtractionDescent badNegDescent = new(Button: -1, Player: 1, PressedAt: 10);
        ExtractionDescent badHighDescent = new(Button: 2, Player: 1, PressedAt: 10);
        Assert.Throws<ArgumentOutOfRangeException>(() => badNegDescent.HoldStartsAt(model));
        Assert.Throws<ArgumentOutOfRangeException>(() => badHighDescent.HoldStartsAt(model));

        ExtractionDescent validDescent = new(Button: 0, Player: 1, PressedAt: 10);
        Assert.Equal(11.5, validDescent.HoldStartsAt(model));
    }
}
