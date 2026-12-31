using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World.Collision;

/// <summary>The bodies aboard the real Frigate that come and go on their own.</summary>
public sealed class FrigateBodiesTests
{
    [RealDataFact]
    public void Everything_with_a_state_has_its_bodies()
    {
        FrigateDevices devices = Devices();
        HashSet<(string, DoorPartKind)> parts = [.. Ship().DoorParts.Select(part => (part.Door, part.Kind))];
        (string Actor, DoorPartKind Kind)[] expected =
        [
            .. devices.Shields.SelectMany(shield => new[] { (shield.Actor, DoorPartKind.Breakable), (shield.Actor, DoorPartKind.ClosedLeaf) }),
            .. devices.Shields.Where(shield => shield.Breach is not null).Select(shield => (shield.Actor, DoorPartKind.OpenLeaf)),
            .. devices.Hatches.Select(hatch => (hatch.Actor, DoorPartKind.ClosedLeaf)),
            .. Enumerable.Range(0, FrigateDeviceMembers.RelayPairs).Select(pair => (FrigateDeviceMembers.RelayPart(devices.Relay!.Actor, pair), DoorPartKind.ClosedLeaf)),
            .. devices.Doors.Select(door => (door.Actor, DoorPartKind.ClosedLeaf)),
            .. devices.RisingCore is { } core ? new[] { (core.Actor, DoorPartKind.LoweredLift), (core.Actor, DoorPartKind.RaisedLift) } : [],
            .. (devices.RisingCore?.Shields ?? []).Select(FrigateDeviceMembers.RaisedShield).SelectMany(shield => new[] { (shield, DoorPartKind.Breakable), (shield, DoorPartKind.ClosedLeaf) }),
            .. (devices.WeakPoints ?? []).Select(point => (point.Actor, DoorPartKind.Breakable)),
            .. (devices.Panels ?? []).SelectMany(panel => new[] { (panel.Actor, DoorPartKind.ClosedLeaf), (panel.Actor, DoorPartKind.OpenLeaf) }),
        ];
        (string, DoorPartKind)[] missing = [.. expected.Except(parts)];
        Assert.Empty(missing);

        // Nothing else is a part: nobody would say whether it is there. The weak points of the fans stay whole.
        string[] unknown = [.. parts.Select(part => part.Item1).Except(expected.Select(part => part.Actor))];
        Assert.Empty(unknown);
    }

    /// <summary>The place a shield is hit at is that of its bodies, and nothing of it is left once it is destroyed.</summary>
    [RealDataFact]
    public void Each_cylinder_is_where_its_shield_says()
    {
        FrigateArrival frigate = RealGameData.Data.MapConditions["Frigate"].Frigate!;
        FrigateDeviceStates states = new(Devices(), [], place => place);
        CollisionWorld world = new(new CollisionTrees(ArrivalCollisionTests.Ground(), Ship()), arrivals: [new Arrival(frigate.Level, default, new Rotator(0, 0, 0), () => true) { Parts = [states] }]);
        IArrivalParts parts = states;
        states.Advance(0);
        for (int shield = 0; shield < states.Design.Shields.Count; shield++)
        {
            IReadOnlyList<int> cylinder = world.PartsOf(states, shield, DoorPartKind.Breakable);
            Assert.True(world.Touches(cylinder, states.Cylinders[shield], states.Cylinders[shield], 50));
            Assert.True(parts.Stands(shield, DoorPartKind.Breakable));
            Assert.True(states.Hurt(shield, states.Design.Shields[shield].Health, 0));
            Assert.False(parts.Stands(shield, DoorPartKind.Breakable));
        }
    }

    /// <summary>Each weak point is hit where it says it is. The panel of one is somewhere else once it is open.</summary>
    [RealDataFact]
    public void Each_weak_point_and_panel_is_there_until_the_weak_point_is_destroyed()
    {
        FrigateDevices design = Devices();
        Assert.SkipWhen(design.WeakPoints is null, "The game data was extracted before it had the weak points of the Frigate");
        FrigateArrival frigate = RealGameData.Data.MapConditions["Frigate"].Frigate!;
        FrigateWeakPoints points = new(design, place => place, (_, _) => { });
        CollisionWorld world = new(new CollisionTrees(ArrivalCollisionTests.Ground(), Ship()), arrivals: [new Arrival(frigate.Level, default, new Rotator(0, 0, 0), () => true) { Parts = [points] }]);
        IArrivalParts parts = points;
        Assert.Equal(24, points.Design.Count);
        for (int point = 0; point < points.Design.Count; point++)
        {
            Assert.True(world.Touches(world.PartsOf(points, point, DoorPartKind.Breakable), points.Places[point], points.Places[point], 50));
            points.Reveal(point);
            Assert.True(points.Hurt(point, points.Design[point].Health, 0));
            Assert.False(parts.Stands(point, DoorPartKind.Breakable));
        }

        points.Advance(10);
        Assert.All(design.Panels!, panel =>
        {
            int part = parts.Find(panel.Actor)!.Value;
            Assert.Equal((false, true), (parts.Stands(part, DoorPartKind.ClosedLeaf), parts.Stands(part, DoorPartKind.OpenLeaf)));
            Vector3D shut = world.Middle(world.PartsOf(points, part, DoorPartKind.ClosedLeaf));
            Vector3D open = world.Middle(world.PartsOf(points, part, DoorPartKind.OpenLeaf));
            Assert.InRange(Math.Abs(shut.X - open.X) + Math.Abs(shut.Y - open.Y) + Math.Abs(shut.Z - open.Z), 50, 1000);
        });
    }

    /// <summary>Raised, the cylinders on the core are hit where they went, and no longer where they were.</summary>
    [RealDataFact]
    public void The_core_that_rises_takes_its_cylinders_along()
    {
        FrigateDevices design = Devices();
        Assert.SkipWhen(design.RisingCore is null, "The game data was extracted before it had the core that rises");
        FrigateArrival frigate = RealGameData.Data.MapConditions["Frigate"].Frigate!;
        FrigateDeviceStates states = new(design, [], place => place);
        CollisionWorld world = new(new CollisionTrees(ArrivalCollisionTests.Ground(), Ship()), arrivals: [new Arrival(frigate.Level, default, new Rotator(0, 0, 0), () => true) { Parts = [states] }]);
        states.Advance(0);
        int[] shields = [.. states.Design.Shields.Index().Where(shield => design.RisingCore.Shields.Contains(shield.Item.Actor)).Select(shield => shield.Index)];
        Vector3D[] lowered = [.. shields.Select(shield => states.Cylinders[shield])];
        foreach (int control in Enumerable.Range(0, design.RisingCore.Controls.Count))
        {
            Assert.True(states.TryRaise(control, control, 0));
        }

        for (double now = 0; now < 40; now += 0.1)
        {
            states.Advance(now);
        }

        Assert.True(states.RisingCore!.Up);
        foreach ((int shield, Vector3D before) in shields.Zip(lowered))
        {
            IReadOnlyList<int> cylinder = world.PartsOf(states, states.PartOf(shield), DoorPartKind.Breakable);
            Assert.Equal(before.Z + design.RisingCore.Rise.Z, states.Cylinders[shield].Z, 0.01);
            Assert.True(world.Touches(cylinder, states.Cylinders[shield], states.Cylinders[shield], 50));
            Assert.False(world.Touches(cylinder, before, before, 50));
        }
    }

    [Fact]
    public void Synthetic_frigate_device_member_names_are_distinct_and_deterministic()
    {
        Assert.True(FrigateDeviceMembers.RelayPairs > 0);
        string[] relayParts = [.. Enumerable.Range(0, FrigateDeviceMembers.RelayPairs).Select(pair => FrigateDeviceMembers.RelayPart("BP_Relay", pair))];

        Assert.Equal(relayParts.Length, relayParts.Distinct(StringComparer.Ordinal).Count());
        Assert.All(relayParts, name => Assert.Contains("BP_Relay", name, StringComparison.Ordinal));
        Assert.Equal(relayParts[0], FrigateDeviceMembers.RelayPart("BP_Relay", 0));

        string raised = FrigateDeviceMembers.RaisedShield("BP_Shield_A");
        Assert.NotEmpty(raised);
        Assert.NotEqual("BP_Shield_A", raised);
        Assert.Equal(raised, FrigateDeviceMembers.RaisedShield("BP_Shield_A"));
    }

    [Fact]
    public void Synthetic_frigate_devices_record_holds_rising_core_metadata()
    {
        FrigateDevices devices = new([], [], [], [], [], null);
        Assert.Null(devices.RisingCore);
        Assert.Empty(devices.Shields);
        Assert.Empty(devices.Doors);
        Assert.Empty(devices.Hatches);
    }

    private static FrigateDevices Devices()
    {
        FrigateDevices? devices = RealGameData.Data.MapConditions["Frigate"].Frigate!.Devices;
        Assert.SkipWhen(devices is null, "The game data was extracted before it had the power cores of the Frigate");
        return devices;
    }

    private static MapCollision Ship() => MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out string? problem) ?? throw new InvalidOperationException(problem);
}
