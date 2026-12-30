using Ares.Raid.World.Actors;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Deterministic tests for <see cref="ProbeAlarms"/> guarding against non-finite world times.</summary>
public sealed class ProbeAlarmsTests
{
    private const long Raider = 42;
    private const double Hold = 5;

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_world_time_throws_without_poisoning_alarm_state(double badWorld)
    {
        (HuskStates wrecks, ProbeAlarms alarms) = Create();
        Assert.True(wrecks.TryBreach(0, Raider, 10, Hold));

        Assert.Throws<ArgumentOutOfRangeException>(() => alarms.Advance(badWorld));
        Assert.False(alarms.TryTakeCall(out _));
        Assert.False(alarms.TryTakeNoise(out _));

        // A subsequent valid finite tick still triggers both the call and initial noise cleanly.
        alarms.Advance(10);
        Assert.True(alarms.TryTakeCall(out ProbeCall call));
        Assert.Equal((0, Raider, 0), (call.Wreck, call.Player, call.Number));
        Assert.True(alarms.TryTakeNoise(out Vector3D noise));
        Assert.Equal(new Vector3D(100, 200, 60), noise);
    }

    private static (HuskStates Wrecks, ProbeAlarms Alarms) Create()
    {
        HuskModel model = new("Probe", new HuskBreach(new BunkerInteraction(StandardInteractionType.Hold, Hold, 0.5, null), false, null), []);
        Husk designHusk = new("Cell", null, "Probe0", 0, new HuskPlace(default, 0), []);
        HuskStates wrecks = HuskStates.Of(new Husks([model], [designHusk]), [], 1, Fill)!;
        ProbeAlarm alarm = new(NoiseSeconds: 10, NoisePlace: new Vector3D(0, 0, 10), CallChance: 1.0, CallCooldownSeconds: 30, EnemyTable: "Air", Waves: 1, WaveSeconds: 10);
        DynamicLootPlacement placement = new("Probe", new Vector3D(100, 200, 50), default);
        ProbeAlarms alarms = new(wrecks, [placement], _ => alarm, once: true, seed: 1);
        return (wrecks, alarms);
    }

    private static ContainerItem?[] Fill(HuskModel model, BeaconContainer container, Vector3D place, Random random) => [];
}
