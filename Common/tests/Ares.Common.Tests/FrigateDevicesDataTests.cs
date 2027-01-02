using Ares.Common.Testing;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>What has a state aboard the Frigate in the real game data.</summary>
public sealed class FrigateDevicesDataTests
{
    [RealDataFact]
    public void The_power_cores_of_the_Frigate_are_wired_to_its_hatches_and_exhausts()
    {
        FrigateArrival frigate = RealGameData.Data.MapConditions["Frigate"].Frigate!;
        if (frigate.Devices is not { } devices)
        {
            Assert.Skip("The game data was extracted before it had the power cores of the Frigate");
            return;
        }

        // The size of the two arrays, and where in the first one a few of the shields, exhausts and hatches are.
        Assert.Equal((72, 15), (devices.States.Count, devices.Doors.Count));
        Assert.Equal(devices.States.Count + devices.Doors.Count, devices.States.Concat(devices.Doors.Select(door => door.Actor)).Distinct().Count());
        (int Index, string Name)[] places =
        [
            (13, "Shield_C_49"), (16, "Shield_C_48"), (68, "Shield_C_2"), (36, "Exhaust_C_6"), (59, "Exhaust_C_2"), (15, "ProgressHatch_C_5"), (67, "Hatch_Interior_C_0"),
        ];
        Assert.All(places, place => Assert.EndsWith(place.Name, devices.States[place.Index], StringComparison.Ordinal));

        // Each shield, each hatch and each exhaust that can lose its power has a state.
        Assert.Equal((26, 10, 12), (devices.Shields.Count, devices.Cores.Count, devices.Hatches.Count));
        Assert.All(devices.Shields, shield => Assert.Contains(shield.Actor, devices.States));
        Assert.All(devices.Hatches, hatch => Assert.Contains(hatch.Actor, devices.States));
        Assert.All(devices.Hatches, hatch => Assert.Equal(0.5, hatch.DelaySeconds));
        Assert.All(devices.Shields, shield => Assert.Equal((850.0, 250.0), (shield.Health, shield.MeleeReach)));

        // Raiders can breach eight of them, all behind the same prompt: one press, which goes on by itself.
        FrigateShield[] breachable = [.. devices.Shields.Where(shield => shield.Breach is not null)];
        Assert.Equal(["12", "14", "2", "40", "43", "48", "49", "8"], breachable.Select(shield => shield.Actor[(shield.Actor.LastIndexOf('_') + 1)..]).Order(StringComparer.Ordinal));
        Assert.All(breachable, shield => Assert.Equal((StandardInteractionType.Press, 5.0), (shield.Breach!.Interaction.Type, shield.Breach.Interaction.HoldSeconds)));

        // The relay needs six cores and gets power from five; the sixth is no core of this kind. Four exhausts can stop.
        FrigateRelay relay = devices.Relay!;
        Assert.Equal((6, 5), (relay.ActivationsRequired, devices.Cores.Count(core => core.GivesPower.Contains(relay.Actor))));
        HashSet<string> winds = [.. frigate.Winds!.Select(wind => wind.Actor)];
        string[] stopped = [.. devices.Shields.SelectMany(shield => shield.CutsPower).Concat(devices.Cores.SelectMany(core => core.CutsPower)).Where(winds.Contains)];
        Assert.Equal(["2", "3", "5", "6"], stopped.Select(wind => wind[(wind.LastIndexOf('_') + 1)..]).Order(StringComparer.Ordinal));
        Assert.All(devices.Cores, core => Assert.All(core.Shields, shield => Assert.Contains(devices.Shields, known => known.Actor == shield)));
    }

    [RealDataFact]
    public void Five_ARCs_can_dock_side_by_side_at_the_stern_of_the_Frigate()
    {
        if (RealGameData.Data.MapConditions["Frigate"].Frigate!.Docks is not { } docks)
        {
            Assert.Skip("The game data was extracted before it had the docks of the Frigate");
            return;
        }

        Assert.Equal(5, docks.Points.Count);
        Assert.All(docks.Points, point => Assert.Equal(-2850, point.Translation.Z, 6));
        Assert.All(docks.Points, point => Assert.InRange(point.Translation.X, docks.Entry.Translation.X + 4000, -4000));
        double[] aside = [.. docks.Points.Select(point => point.Translation.Y).Order()];
        Assert.All(aside.Zip(aside.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 600, 660));
    }

    /// <summary>It is the sixth the relay needs, and what the relay powers is the gate to the cargo hold.</summary>
    [RealDataFact]
    public void Three_controls_raise_the_central_core_with_four_shields()
    {
        FrigateArrival frigate = RealGameData.Data.MapConditions["Frigate"].Frigate!;
        if (frigate is not { Devices: { RisingCore: { } core } devices, Doors: { } doors })
        {
            Assert.Skip("The game data was extracted before it had the central core of the Frigate");
            return;
        }

        Assert.Contains(core.Actor, devices.States);
        Assert.Equal((3, 4.0, 2.0, 1.0), (core.Controls.Count, core.CompletionSeconds, core.CancellationSeconds, core.BufferSeconds));
        Assert.Equal(3, core.Controls.Select(control => (control.Component, control.Location)).Distinct().Count());
        Assert.All(core.Controls, control => Assert.Equal((StandardInteractionType.Continuous, 0.0), (control.Interaction.Type, control.Interaction.HoldSeconds)));
        Assert.Equal((0.0, 0.0, 1250.0, 20.0), (core.Rise.X, core.Rise.Y, core.Rise.Z, core.RiseSeconds));
        Assert.Equal(["0", "1", "10", "9"], core.Shields.Select(shield => shield[(shield.LastIndexOf('_') + 1)..]).Order(StringComparer.Ordinal));
        Assert.Contains(devices.Relay!.Actor, core.GivesPower);

        FrigateDoor gate = Assert.Single(doors, door => door.OpensWithPower);
        Assert.Equal(devices.Relay.GivesPower, [gate.Door.Actor]);
        Assert.Equal((0, 0, true), (gate.Sensors.Count, gate.WeakPoints.Count, gate.StaysOpen));
    }

    /// <summary>Eight more are on the fans, which name them themselves.</summary>
    [RealDataFact]
    public void Four_weak_points_open_each_sealed_door_and_one_each_panel()
    {
        FrigateArrival frigate = RealGameData.Data.MapConditions["Frigate"].Frigate!;
        if (frigate is not { Devices: { WeakPoints: { } points, Panels: { } panels } devices, Doors: { } doors })
        {
            Assert.Skip("The game data was extracted before it had the weak points of the Frigate");
            return;
        }

        Assert.Equal((32, 8, 8), (points.Count, panels.Count, points.Count(point => point.Opens is null)));
        Assert.All(points, point => Assert.Equal(200, point.Health));
        Assert.All(panels, panel => Assert.Equal((true, 1), (devices.States.Contains(panel.Actor), points.Count(point => point.Opens == panel.Actor))));
        Assert.All(panels, panel => Assert.Equal(1, panel.OpeningSeconds));
        FrigateDoor[] sealedDoors = [.. doors.Where(door => door.WeakPoints.Count > 0)];
        Assert.Equal(4, sealedDoors.Length);
        Assert.All(sealedDoors, door => Assert.Equal(4, door.WeakPoints.Count));
        Assert.All(sealedDoors, door => Assert.Equal(door.WeakPoints.Order(StringComparer.Ordinal), points.Where(point => point.Opens == door.Door.Actor).Select(point => point.Actor)));

        // Two start hidden, each at the panel behind one of the bridges to the sides.
        Assert.Equal(["34", "37"], points.Where(point => point.StartsHidden).Select(point => point.Actor[(point.Actor.LastIndexOf('_') + 1)..]));
    }
}
