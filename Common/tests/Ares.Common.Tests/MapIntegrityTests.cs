using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>
/// Structural and cross-reference integrity checks across every extracted raid map in <see cref="RealGameData"/>:
/// playable areas, player starts, extraction points, Raider Hatches, MultiProbes, lighting scenarios, doors,
/// exploit prevention areas, flash freezes, and ice blockers.
/// </summary>
public sealed class MapIntegrityTests
{
    public static TheoryData<string> Maps => RealGameData.IsConfigured ? [.. RealGameData.Data.Maps.Select(map => map.WorldName)] : [""];

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_map_has_valid_playable_area_and_player_starts_inside_it(string name)
    {
        if (!RealGameData.IsConfigured)
        {
            Assert.Skip(RealGameData.SkipReason);
        }

        MapData map = RealGameData.Data.Map(name);
        PlayableAreaPlacement area = Assert.Single(map.PlayableAreas);
        Assert.True(area.Points.Length >= 3, $"{name}: playable area has fewer than 3 vertices");
        Assert.True(map.PlayerStarts.Length >= 5, $"{name}: expected at least 5 player starts, found {map.PlayerStarts.Length}");

        List<string> empty = [];
        List<string> nonFinite = [];
        List<string> outside = [];
        foreach (PlayerStart start in map.PlayerStarts)
        {
            if (start.SpawnPoints.Count == 0)
            {
                if (start.ClassName == PlayerStartClassNames.Group)
                {
                    empty.Add(start.Actor);
                }
                else if (!IsFinite(start.RootLocation))
                {
                    nonFinite.Add(start.Actor);
                }
                else if (!Encloses(area.Points, start.RootLocation))
                {
                    outside.Add(start.Actor);
                }

                continue;
            }

            foreach (Transform point in start.SpawnPoints)
            {
                if (!IsFinite(point.Translation))
                {
                    nonFinite.Add(start.Actor);
                }
                else
                {
                    Vector3D offset = start.RootRotation.Rotate(point.Translation);
                    Vector3D world = new(start.RootLocation.X + offset.X, start.RootLocation.Y + offset.Y, start.RootLocation.Z + offset.Z);
                    if (!Encloses(area.Points, world))
                    {
                        outside.Add(start.Actor);
                    }
                }
            }
        }

        Assert.True(empty.Count == 0, $"{name}: player starts without spawn points: {string.Join(", ", empty)}");
        Assert.True(nonFinite.Count == 0, $"{name}: player starts with non-finite coordinates: {string.Join(", ", nonFinite)}");
        Assert.True(outside.Count == 0, $"{name}: player starts outside playable area: {string.Join(", ", outside)}");
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_extraction_point_has_model_summon_button_and_known_cell(string name)
    {
        if (!RealGameData.IsConfigured)
        {
            Assert.Skip(RealGameData.SkipReason);
        }

        MapData map = RealGameData.Data.Map(name);
        Assert.True(map.ExtractionPoints.Length + map.MultiProbes.Length > 0, $"{name}: has no extraction points or MultiProbes");
        HashSet<string> knownCells = KnownCells(map);

        foreach (ExtractionPointPlacement point in map.ExtractionPoints)
        {
            Assert.False(string.IsNullOrWhiteSpace(point.Actor), $"{name}: extraction point has blank actor");
            Assert.False(string.IsNullOrWhiteSpace(point.Cell), $"{name}: extraction point {point.Actor} has blank cell");
            Assert.True(IsFinite(point.Location), $"{name}: extraction point {point.Actor} has non-finite location");
            Assert.Contains(point.Cell, knownCells);

            ExtractionPointModel model = map.ExtractionModels[point.Kind];
            Assert.Contains(model.Buttons, button => button.Role == ExtractionButtonRole.Summon);
        }
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_raider_hatch_has_model_and_valid_placement(string name)
    {
        if (!RealGameData.IsConfigured)
        {
            Assert.Skip(RealGameData.SkipReason);
        }

        MapData map = RealGameData.Data.Map(name);
        if (map.Hatches.IsDefaultOrEmpty)
        {
            return;
        }

        Assert.NotNull(map.ExtractionHatch);
        HashSet<string> knownCells = KnownCells(map);

        foreach (HatchPlacement hatch in map.Hatches)
        {
            Assert.False(string.IsNullOrWhiteSpace(hatch.Actor), $"{name}: hatch has blank actor");
            Assert.False(string.IsNullOrWhiteSpace(hatch.DataAsset), $"{name}: hatch {hatch.Actor} has blank dataAsset");
            Assert.True(IsFinite(hatch.Location), $"{name}: hatch {hatch.Actor} has non-finite location");
            if (hatch.Cell is not null)
            {
                Assert.Contains(hatch.Cell, knownCells);
            }
        }
    }

    [RealDataFact]
    public void Pendola_pass_multiprobes_have_model_and_valid_landing_spots()
    {
        MapData map = RealGameData.Data.Map(GameNames.Maps.PendolaPass);
        Assert.Equal(4, map.MultiProbes.Length);
        Assert.NotNull(map.MultiProbeModel);
        Assert.Equal(MultiProbeClasses.Pods, map.MultiProbeModel.SeatYaws.Length);

        foreach (MultiProbePlacement probe in map.MultiProbes)
        {
            Assert.False(string.IsNullOrWhiteSpace(probe.Actor));
            Assert.True(IsFinite(probe.Location), $"{probe.Actor}: non-finite console location");
            Assert.False(probe.LandingSpots.IsDefaultOrEmpty, $"{probe.Actor}: has no landing spots");
            Assert.All(probe.LandingSpots, spot => Assert.True(IsFinite(spot.Location), $"{probe.Actor}: non-finite landing spot"));
        }
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_map_has_valid_lighting_scenarios_and_data_layer_references(string name)
    {
        if (!RealGameData.IsConfigured)
        {
            Assert.Skip(RealGameData.SkipReason);
        }

        MapData map = RealGameData.Data.Map(name);
        Assert.NotEmpty(map.LightingScenarios);
        Assert.NotEmpty(map.RaidLightings);
        Assert.All(map.RaidLightings, row => Assert.True(row.Weight > 0));
        Assert.Empty(map.RaidLightings.Except(map.SelectableLightings));

        HashSet<string> tags = new(map.LightingScenarios.Select(row => row.Tag), StringComparer.OrdinalIgnoreCase);
        foreach (LightingScenario scenario in map.LightingScenarios)
        {
            Assert.False(string.IsNullOrWhiteSpace(scenario.Tag), $"{name}: lighting scenario has blank tag");
            Assert.StartsWith("/Game/", scenario.DataLayerPackage, StringComparison.Ordinal);
            Assert.NotEqual(0UL, scenario.DataLayerExportHash);
        }

        foreach (KeyValuePair<string, IReadOnlyList<WeightedLighting>> group in map.RoundLightingGroups)
        {
            Assert.All(group.Value, choice => Assert.True(tags.Contains(choice.Tag), $"{name}: round lighting group {group.Key} references missing tag {choice.Tag}"));
        }
    }

    [RealDataFact]
    public void Riven_tides_extracts_frigate_overcast_lighting_with_valid_data_layer()
    {
        MapData map = RealGameData.Data.Map(GameNames.Maps.RivenTides);
        LightingScenario frigate = Assert.Single(map.LightingScenarios, row => row.Tag.Equals("Lighting.frigate.riventides", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("/Game/", frigate.DataLayerPackage, StringComparison.Ordinal);
        Assert.NotEqual(0UL, frigate.DataLayerExportHash);
        Assert.Equal(0, frigate.Weight);
    }

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_map_has_valid_doors_and_exploit_prevention_areas(string name)
    {
        if (!RealGameData.IsConfigured)
        {
            Assert.Skip(RealGameData.SkipReason);
        }

        MapData map = RealGameData.Data.Map(name);
        Assert.NotEmpty(map.Doors);
        Assert.NotEmpty(map.ExploitPreventionAreas);
        HashSet<string> knownCells = KnownCells(map);

        Assert.All(map.Doors, door =>
        {
            Assert.False(string.IsNullOrWhiteSpace(door.Actor));
            Assert.Contains(door.Cell, knownCells);
        });

        Assert.All(map.ExploitPreventionAreas, area =>
        {
            Assert.False(string.IsNullOrWhiteSpace(area.Actor));
            Assert.Contains(area.Cell, knownCells);
            Assert.False(area.Triggers.IsDefaultOrEmpty, $"{name}: exploit prevention area {area.Actor} has no trigger boxes");
        });
    }

    [RealDataFact]
    public void Buried_city_metro_barriers_match_metro_station_tags()
    {
        MapData map = RealGameData.Data.Map(GameNames.Maps.BuriedCity);
        string[] stations = [.. map.ExtractionPoints.Where(point => point.MetroTag is not null).Select(point => point.MetroTag!).Order(StringComparer.Ordinal)];
        string[] barriers = [.. map.Doors.Where(door => door.MetroTag is not null).Select(door => door.MetroTag!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        Assert.NotEmpty(stations);
        Assert.Equal(stations, barriers);
    }

    [RealDataFact]
    public void Pendola_pass_flash_freezes_and_ice_blockers_are_well_formed()
    {
        MapData map = RealGameData.Data.Map(GameNames.Maps.PendolaPass);
        Assert.NotNull(map.FlashFreezes);
        Assert.NotEmpty(map.FlashFreezes.Areas);
        Assert.All(map.FlashFreezes.Areas, area =>
        {
            Assert.True(IsFinite(area.Center));
            Assert.True(area.Radius > 0);
            Assert.True(area.HalfHeight > 0);
        });

        Assert.Equal(14, map.IceBlockers.Length);
        Assert.All(map.IceBlockers, blocker =>
        {
            Assert.False(string.IsNullOrWhiteSpace(blocker.Actor));
            Assert.True(IsFinite(blocker.Location));
            Assert.True(blocker.Health > 0);
            Assert.True(blocker.RefreezeDelay > 0);
            Assert.True(blocker.FlashFreezeRefreezeDelay > 0);
        });
    }

    private static HashSet<string> KnownCells(MapData map)
    {
        HashSet<string> cells = new(StringComparer.Ordinal) { map.MapPackage };
        foreach (string cell in map.StreamingCells)
        {
            cells.Add(cell);
        }

        foreach (PlacedLevel level in map.PlacedLevels.Values)
        {
            cells.Add(level.Package);
        }

        return cells;
    }

    private static bool IsFinite(Vector3D v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);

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
}
