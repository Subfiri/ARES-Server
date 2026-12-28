using System.Numerics;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A raid from its start to the ways out, on every extracted map.</summary>
public sealed class MapRaidTests
{
    // Longer than any extraction point takes from the call until it has left.
    private const double LongestExtraction = 300;

    // Farthest a player start stands above the ground, in centimetres.
    private const double GreatestStartHeight = 300;

    /// <summary>The extracted maps; one empty name, which every test skips, without real game data.</summary>
    public static TheoryData<string> Maps => RealGameData.IsConfigured ? [.. RealGameData.Data.Maps.Select(map => map.WorldName)] : [""];

    [Theory]
    [MemberData(nameof(Maps))]
    public void A_player_starts_on_the_ground_inside_the_playable_area(string name)
    {
        RaidGameData data = Load(name);
        MapCollision collision = RealMaps.Collision(name);

        // The raid's own world: many starts stand in tunnels of a data layer.
        RaidWorld raid = new ScriptedPlayer(gameData: data, collision: collision).Raid;
        CollisionWorld world = raid.Collision!;
        PlayableAreaPlacement area = Assert.Single(data.Map.PlayableAreas);
        IReadOnlyList<PlayerStart> starts = Spawns.Eligible(data.Map, data.Map.Rounds[0], raid.ActiveDataLayers);

        Assert.True(starts.Count >= 5, $"{starts.Count} player starts");
        List<string> outside = [];
        List<string> floating = [];
        foreach (PlayerStart start in starts)
        {
            for (int slot = 0; slot < start.SpawnPoints.Count; slot++)
            {
                Vector3D location = Spawns.Place(start, slot).Location;
                if (!Encloses(area.Points, location))
                {
                    outside.Add($"{start.Actor}/{slot}");
                }

                if (world.GroundHeight(location.X, location.Y, location.Z, GreatestStartHeight, PlacementFlags.BlocksPawn) is null)
                {
                    floating.Add($"{start.Actor}/{slot}");
                }
            }
        }

        Assert.True(outside.Count == 0, $"Outside the playable area: {string.Join(", ", outside)}");
        Assert.True(floating.Count == 0, $"Without ground: {string.Join(", ", floating)}");
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Raids_draw_among_the_weathers_of_their_map_by_weight(string name)
    {
        RaidGameData data = Load(name);
        Assert.NotEmpty(data.Map.RaidLightings);

        double weights = data.Map.RaidLightings.Sum(row => row.Weight);
        double before = 0;
        foreach (LightingScenario weather in data.Map.RaidLightings)
        {
            // A draw just inside each end of the weather's share of the weights.
            foreach (double share in (double[])[before + (0.01 * weather.Weight), before + (0.99 * weather.Weight)])
            {
                RaidWorlds worlds = new(data, () => 0, random: () => (int)(int.MaxValue * share / weights));
                worlds.Prepare(Guid.NewGuid().ToString(), [1]);
                Assert.Equal(weather.Tag, worlds.Current!.Lighting);
            }

            before += weather.Weight;
        }
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_weather_no_map_condition_brings_can_be_set(string name)
    {
        RaidGameData data = Load(name);
        Assert.Empty(data.Map.RaidLightings.Except(data.Map.SelectableLightings));

        foreach (LightingScenario scenario in data.Map.SelectableLightings)
        {
            RaidWorlds worlds = new(data, () => 0, lighting: scenario.Tag, random: () => 0);
            worlds.Prepare(Guid.NewGuid().ToString(), [1]);
            Assert.Equal(scenario.Tag, worlds.Current!.Lighting);
        }

        // The night belongs to Night Raid.
        foreach (LightingScenario night in data.Map.LightingScenarios.Where(row => row.Tag is "Lighting.Night" or "Lighting.Night.FrozenTrail"))
        {
            Assert.DoesNotContain(night, data.Map.SelectableLightings);
            Assert.Throws<ArgumentException>(() => new RaidWorlds(data, () => 0, lighting: night.Tag));
        }
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void The_client_gets_every_way_out_once_its_levels_are_visible(string name)
    {
        ScriptedPlayer session = Playing(name);
        MapData map = session.Raid.GameData.Map;

        Assert.True(map.ExtractionPoints.Length + map.MultiProbes.Length > 0, "no extraction point");
        Assert.Equal(map.ExtractionPoints.Length, session.Channels.ExtractionPointsReady);
        Assert.Equal(map.MultiProbes.Length, session.Channels.ProbesReady);
        Assert.Equal(map.Hatches.Length, session.Channels.HatchesReady);
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void The_character_is_registered_to_the_playable_area_of_its_map(string name)
    {
        ScriptedPlayer session = Playing(name);
        RaidWorld raid = session.Raid;
        BitWriter registration = new();
        raid.State.PlayableAreaRegistration(session.Player).Write(registration);

        int opened = session.Sent.FindIndex(bunch => bunch is { Channel: ChannelLayout.PlayableArea, Opened: true });
        int registered = session.Sent.FindIndex(bunch => bunch is { Channel: ChannelLayout.Pawn, Opened: false, PackageExports: false }
            && bunch.PayloadBits == registration.Length && bunch.Payload.AsSpan().SequenceEqual(registration.ToArray()));

        Assert.InRange(opened, 0, registered - 1);
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void A_way_out_closes_with_its_level_and_opens_again_with_it(string name)
    {
        ScriptedPlayer session = Playing(name);
        MapData map = session.Raid.GameData.Map;
        string[] cells = [.. map.ExtractionPoints.Select(point => point.Cell).Concat(map.Hatches.Select(hatch => hatch.Cell).OfType<string>())
            .Where(cell => cell != map.MapPackage).Distinct()];
        int points = map.ExtractionPoints.Count(point => !cells.Contains(point.Cell));
        int hatches = map.Hatches.Count(hatch => hatch.Cell is null || !cells.Contains(hatch.Cell));

        session.ReportVisible([.. cells.Select(cell => (cell, false, false))]);
        Serve(200);
        Assert.Equal((points, hatches), (session.Channels.ExtractionPointsReady, session.Channels.HatchesReady));

        session.ReportVisible([.. cells.Select(cell => (cell, true, false))]);
        Serve(210);
        Assert.Equal((map.ExtractionPoints.Length, map.Hatches.Length), (session.Channels.ExtractionPointsReady, session.Channels.HatchesReady));
        return;

        void Serve(double from)
        {
            for (double at = from; at < from + 10; at += 0.5)
            {
                session.Service(at);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void An_airshaft_opens_only_once_its_fan_stands_still(string name)
    {
        RaidWorld raid = new ScriptedPlayer(gameData: Load(name)).Raid;
        foreach (ExtractionPoint point in raid.Extraction.Points.Where(point => point.Model.Fan is not null))
        {
            int button = point.Model.Buttons.ToList().FindIndex(candidate => candidate.Role == ExtractionButtonRole.Summon);
            Assert.NotNull(raid.ExtractionStates.Call(point.Index, button, 1, 100));
            double still = 100 + point.Model.Fan!.BrakeDelaySeconds + point.Model.Fan.StopSeconds;
            raid.ExtractionStates.Advance(still - 0.1);
            Assert.Equal(ExtractionState.Arriving, raid.ExtractionStates.Get(point.Index).State);
        }
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_extraction_point_takes_the_player_who_calls_it_out(string name)
    {
        RaidGameData data = Load(name);
        for (int index = 0; index < data.Map.ExtractionPoints.Length; index++)
        {
            int number = index;
            ScriptedPlayer session = Playing(name, raid => Inside(raid.Extraction.Points[number]));
            ExtractionPoint point = session.Raid.Extraction.Points[index];
            int button = point.Model.Buttons.ToList().FindIndex(candidate => candidate.Role == ExtractionButtonRole.Summon);
            Assert.Equal([session.Principal.UserId], session.Raid.PlayersInside(index));
            Assert.NotNull(session.Raid.ExtractionStates.Call(index, button, session.Principal.UserId, session.Raid.WorldSeconds(session.Raid.Clock())));

            Assert.True(Leaves(session), $"{point.Name} never left: {session.Raid.ExtractionStates.Get(index)}");
            Assert.StartsWith($"{index}@", session.Channels.Departure, StringComparison.Ordinal);
        }

        for (int index = 0; index < data.Map.MultiProbes.Length; index++)
        {
            int console = index;
            ScriptedPlayer session = Playing(name);
            MultiProbeStates states = session.Raid.MultiProbeStates;
            Assert.True(states.Call(console, session.Raid.WorldSeconds(session.Raid.Clock())));

            Assert.True(Leaves(session, Board), $"{data.Map.MultiProbes[index].Actor} never left: {states.Get(index)}");
            Assert.StartsWith($"probe{index}@", session.Channels.Departure, StringComparison.Ordinal);
            continue;

            // The caller gets into the capsule's last pod as soon as it is down.
            void Board(double world)
            {
                if (states.Get(console) is { State: ExtractionState.Ready, Capsule: { } capsule } && states.PodOf(session.Principal.UserId) is null)
                {
                    Assert.True(states.Enter(capsule, MultiProbeClasses.Pods - 1, session.Principal.UserId, world));
                }
            }
        }

        return;

        // Whether the player leaves in the time an extraction point takes at most, doing what they do at each world time.
        static bool Leaves(ScriptedPlayer session, Action<double>? act = null)
        {
            double called = session.Raid.Clock();
            for (double at = called; at < called + LongestExtraction && !session.Member.Departed; at += 0.5)
            {
                session.Service(at);
                act?.Invoke(session.Raid.WorldSeconds(at));
            }

            return session.Member.Departed;
        }
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void A_player_who_quits_in_a_closing_extraction_point_of_any_kind_is_out(string name)
    {
        foreach (int index in Load(name).Map.ExtractionPoints.Index().DistinctBy(point => point.Item.Kind).Select(point => point.Index))
        {
            ScriptedPlayer session = Playing(name, raid => Inside(raid.Extraction.Points[index]));
            ExtractionPoint point = session.Raid.Extraction.Points[index];
            int button = point.Model.Buttons.ToList().FindIndex(candidate => candidate.Role == ExtractionButtonRole.Summon);
            double called = session.Raid.Clock();
            Assert.NotNull(session.Raid.ExtractionStates.Call(index, button, session.Principal.UserId, session.Raid.WorldSeconds(called)));
            for (double at = called; at < called + LongestExtraction && session.Raid.ExtractionStates.Get(index).State != ExtractionState.Closing; at += 0.5)
            {
                session.Service(at);
            }

            Assert.Equal((ExtractionState.Closing, false), (session.Raid.ExtractionStates.Get(index).State, session.Member.Departed));
            session.Channels.Closed();
            Assert.Equal((true, RaidOutcomes.Extracted), (session.Member.Departed, session.Member.End?.Outcome));
        }
    }

    [Fact]
    public void The_barriers_of_a_metro_station_come_down_when_it_shuts_down()
    {
        ScriptedPlayer session = Playing(GameNames.Maps.BuriedCity);
        RaidWorld raid = session.Raid;
        Dictionary<string, int[]> barriers = raid.GameData.Map.Doors.Index().Where(door => door.Item.MetroTag is not null)
            .GroupBy(door => door.Item.MetroTag!, door => door.Index).ToDictionary(group => group.Key, group => group.ToArray());
        ExtractionPoint[] stations = [.. raid.Extraction.Points.Where(point => point.Placement.MetroTag is not null)];
        Assert.Equal(barriers.Keys.Order(StringComparer.Ordinal), stations.Select(point => point.Placement.MetroTag!).Order(StringComparer.Ordinal));

        double now = raid.Clock();
        HashSet<int> down = [];
        foreach (ExtractionPoint station in stations)
        {
            Assert.Equal(down.Order(), Usable());
            raid.ExtractionStates.ShutDown(station.Index, raid.WorldSeconds(now));
            raid.Tick(now += 0.1);
            down.UnionWith(barriers[station.Placement.MetroTag!]);
        }

        Assert.Equal(down.Order(), Usable());
        return;

        IEnumerable<int> Usable() => barriers.Values.SelectMany(doors => doors).Where(raid.DoorStates.Usable).Order();
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Only_the_locked_rooms_of_the_raid_burn_who_stands_in_them(string name)
    {
        RaidWorld raid = new ScriptedPlayer(gameData: Load(name)).Raid;
        MapData map = raid.GameData.Map;
        Assert.NotEmpty(raid.Doors.Areas);

        raid.ExploitAreas.Advance(1, raid.Doors.Areas.SelectMany(area => area.Placement.Triggers).Select(box => box.Center));

        Assert.All(raid.Doors.Areas, area => Assert.Equal(
            Used(area.Placement.DataLayer) && area.Doors.Any(door => Used(map.Doors[door.Index].DataLayer)) ? ExploitPreventionAreaState.Active : ExploitPreventionAreaState.Disabled,
            raid.ExploitAreas.Get(area.Index)));
        Assert.All(raid.Doors.Doors.Where(door => !Used(map.Doors[door.Index].DataLayer)), door =>
            Assert.False(raid.DoorStates.Usable(door.Index) || raid.DoorStates.Breachable(door.Index) || raid.DoorStates.Unlockable(door.Index)));

        return;

        bool Used(string? layer) => layer is null || raid.ActiveDataLayers.Contains(layer);
    }

    /// <summary>
    /// The names of the ARCs' projectiles, sent ahead of the first bullet, fit into the packets whatever the map. The last
    /// player to join needs the most room: the ids of their objects are higher, which takes more bits.
    /// </summary>
    [Theory]
    [MemberData(nameof(Maps))]
    public void The_bullets_of_an_arc_near_the_last_player_to_join_reach_their_client(string name)
    {
        // As many as every map has squad starts for.
        ScriptedPlayer session = Playing(name, earlier: 14);
        RaidWorld raid = session.Raid;
        Vector3D at = session.Member.Spawn.Location;
        WorldArc arc = raid.Arcs.Spawn(Arcs.Wasp, at with { Z = at.Z + 1000 }, default)!;
        string projectile = raid.GameData.ArcBuilds[Arcs.Wasp].Weapon!.Ability.ProjectileClass;
        bool shown = false;
        for (double time = 200; time < 210 && !shown; time += 0.3)
        {
            raid.Arcs.FireLog(arc).Add(new ArcShotMessage(time, at, new Vector3(40000, 0, 0), 80000, 1, projectile));
            session.Sent.Clear();
            session.Service(time);
            shown = session.Sent.Any(bunch => bunch is { Channel: ChannelLayout.Controller, Sequence: null });
        }

        Assert.True(shown);
    }

    // A player of a raid on the map who has every level with a way out or the playable area, standing where they spawned or
    // at a given place, and who joined after a number of others.
    private static ScriptedPlayer Playing(string name, Func<RaidWorld, Vector3D>? position = null, int earlier = 0)
    {
        ScriptedPlayer session = new(gameData: Load(name));
        for (int joined = 1; joined <= earlier; joined++)
        {
            session = new ScriptedPlayer(session, session.Principal.UserId + 1);
        }

        MapData map = session.Raid.GameData.Map;
        session.Possess();
        string[] levels = [.. map.ExtractionPoints.Select(point => point.Cell).Concat(map.Hatches.Select(hatch => hatch.Cell).OfType<string>())
            .Append(session.Raid.Imports.PlayableArea.Level).Distinct()];
        session.ReportVisible([.. levels.Where(level => level != map.MapPackage && level != session.Door.Cell).Select(level => (level, true, false))]);
        for (double at = 100; at < 125; at += 0.5)
        {
            session.Service(at);
        }

        session.Settle(30, 125, position?.Invoke(session.Raid));
        return session;
    }

    private static Vector3D Inside(ExtractionPoint point)
    {
        Vector3D offset = point.Placement.Rotation.Rotate(point.Model.ZoneLocation);
        return new Vector3D(point.Placement.Location.X + offset.X, point.Placement.Location.Y + offset.Y, point.Placement.Location.Z + offset.Z);
    }

    // Whether a location is inside an outline seen from above: a line from it crosses the outline an odd number of times.
    private static bool Encloses(IReadOnlyList<Vector3D> outline, Vector3D location)
    {
        bool inside = false;
        for (int index = 0; index < outline.Count; index++)
        {
            Vector3D from = outline[index];
            Vector3D to = outline[(index + 1) % outline.Count];
            if ((from.Y > location.Y) != (to.Y > location.Y)
                && location.X < from.X + ((to.X - from.X) * (location.Y - from.Y) / (to.Y - from.Y)))
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static RaidGameData Load(string name) => RealMaps.Game(name);
}
