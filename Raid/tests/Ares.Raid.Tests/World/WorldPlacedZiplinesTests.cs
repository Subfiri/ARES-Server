using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class WorldPlacedZiplinesTests
{
    private const long OtherPlayerId = 43;
    private static readonly RoundShooter s_owner = new(1, 10, 0, default, false);

    [Fact]
    public void Game_file_constants_match_extracted_deployable_zipline_assets()
    {
        Assert.Equal(6000, DeployableZiplineDefaults.DeployRange);
        Assert.Equal(500, DeployableZiplineDefaults.MinLength);
        Assert.Equal(6000, DeployableZiplineDefaults.MaxLength);
        Assert.Equal(3, DeployableZiplineDefaults.ChargeTimerDuration);
        Assert.Equal(0.4, DeployableZiplineDefaults.Weight);
        Assert.Equal(3, DeployableZiplineDefaults.MaxStackCount);
        Assert.True(DeployableZiplineDefaults.ConsumedOnUse);
        Assert.Equal(0.25, DeployableZiplineDefaults.EquipTime);
        Assert.Equal(0.3, DeployableZiplineDefaults.UnequipTimeToItems);
        Assert.Equal(0.25, DeployableZiplineDefaults.ReEquipTimeFromItem);
        Assert.Equal(793992947, DeployableZiplineDefaults.AssetId);
        Assert.Equal("Online.Item.Gadget.Deployable.Zipline", DeployableZiplineDefaults.PersistenceIdentifier);
        Assert.True(DeployableZiplineDefaults.ScaleOnEquip);
        Assert.Equal(0.3, DeployableZiplineDefaults.StartScale);
        Assert.Equal(0.5, DeployableZiplineDefaults.ScaleTimeHorizon);
    }

    [Fact]
    public void TryPlace_accepts_valid_span_and_rejects_out_of_bounds_spans()
    {
        WorldPlacedZiplines ziplines = new(4);
        Vector3D start = default;

        Assert.False(ziplines.TryPlace(s_owner, start, new Vector3D(499, 0, 0), 1.0, out RaidPlacedZipline? tooShort));
        Assert.Null(tooShort);
        Assert.False(ziplines.TryPlace(s_owner, start, new Vector3D(6001, 0, 0), 1.0, out RaidPlacedZipline? tooLong));
        Assert.Null(tooLong);

        Assert.True(ziplines.TryPlace(s_owner, start, new Vector3D(500, 0, 0), 1.0, out RaidPlacedZipline? minValid));
        Assert.NotNull(minValid);
        Assert.Equal(0, minValid.Index);
        Assert.Equal(PlacedZiplinePhase.Standing, minValid.Phase);
        Assert.False(minValid.Gone);

        Assert.True(ziplines.TryPlace(s_owner, start, new Vector3D(6000, 0, 0), 2.0, out RaidPlacedZipline? maxValid));
        Assert.NotNull(maxValid);
        Assert.Equal(1, maxValid.Index);
        Assert.Equal(2, ziplines.Live.Count);
    }

    [Fact]
    public void CanPlace_enforces_player_deploy_range_on_both_anchors()
    {
        Vector3D player = default;

        Assert.True(WorldPlacedZiplines.CanPlace(player, new Vector3D(0, 0, 0), new Vector3D(1000, 0, 0)));
        Assert.True(WorldPlacedZiplines.CanPlace(player, new Vector3D(5000, 0, 0), new Vector3D(6000, 0, 0)));
        Assert.False(WorldPlacedZiplines.CanPlace(player, new Vector3D(6001, 0, 0), new Vector3D(5000, 0, 0)));
        Assert.False(WorldPlacedZiplines.CanPlace(player, new Vector3D(5000, 0, 0), new Vector3D(6001, 0, 0)));
    }

    [Fact]
    public void TryPlace_evicts_oldest_standing_zipline_when_capacity_is_reached()
    {
        WorldPlacedZiplines ziplines = new(2);

        Assert.True(ziplines.TryPlace(s_owner, default, new Vector3D(1000, 0, 0), 1.0, out RaidPlacedZipline? first));
        Assert.True(ziplines.TryPlace(s_owner, default, new Vector3D(1500, 0, 0), 2.0, out RaidPlacedZipline? second));
        Assert.True(ziplines.TryPlace(s_owner, default, new Vector3D(2000, 0, 0), 3.0, out RaidPlacedZipline? third));

        Assert.True(first!.Gone);
        Assert.Equal(PlacedZiplinePhase.Removed, first.Phase);
        Assert.False(second!.Gone);
        Assert.False(third!.Gone);
        Assert.Equal([1, 2], ziplines.Live);
        Assert.Equal(3, ziplines.All.Count);
    }

    [Fact]
    public void Remove_transitions_standing_zipline_once_and_ignores_invalid_indexes()
    {
        WorldPlacedZiplines ziplines = new(4);
        Assert.True(ziplines.TryPlace(s_owner, default, new Vector3D(1200, 0, 0), 1.0, out RaidPlacedZipline? placed));

        Assert.False(ziplines.Remove(-1));
        Assert.False(ziplines.Remove(5));
        Assert.True(ziplines.Remove(placed!.Index));
        Assert.False(ziplines.Remove(placed.Index));
        Assert.True(placed.Gone);
        Assert.Empty(ziplines.Live);
    }

    [Fact]
    public void ToRideLine_returns_geometry_matching_start_and_length()
    {
        WorldPlacedZiplines ziplines = new(4);
        Vector3D start = new(100, 200, 300);
        Vector3D end = new(1100, 200, 500);
        Assert.True(ziplines.TryPlace(s_owner, start, end, 1.0, out RaidPlacedZipline? placed));

        ZiplineLine ride = placed!.ToRideLine();
        double expectedLength = Math.Sqrt((1000.0 * 1000.0) + (200.0 * 200.0));
        Assert.Equal(start, ride.Start);
        Assert.Equal(expectedLength, ride.Length, 6);
        Assert.Equal(ZiplineClasses.LaunchedThresholdHome, ride.ForcedTravelDirectionThresholdHome);
    }

    [Fact]
    public void PlacedZiplineBunches_guid_mapping_and_bunch_encoding_round_trip()
    {
        _ = TestGameData.Raid;
        ScriptedPlayer player = new();
        PlacedZiplineBunches bunches = player.Raid.PlacedZiplineBunches;
        ulong actorGuid = PlacedZiplineBunches.Guid(3);
        ulong interactionGuid = PlacedZiplineBunches.AttachInteraction(3);

        Assert.Equal(3, PlacedZiplineBunches.IndexOf(actorGuid, interaction: false));
        Assert.Equal(3, PlacedZiplineBunches.IndexOf(interactionGuid, interaction: true));
        Assert.Null(PlacedZiplineBunches.IndexOf(actorGuid, interaction: true));
        Assert.Null(PlacedZiplineBunches.IndexOf(interactionGuid, interaction: false));
        Assert.Null(PlacedZiplineBunches.IndexOf(0x1000, interaction: false));
        Assert.Null(PlacedZiplineBunches.IndexOf(actorGuid + 1, interaction: false));

        WorldPlacedZiplines ziplines = new(4);
        Assert.True(ziplines.TryPlace(s_owner, default, new Vector3D(1000, 0, 0), 1.0, out RaidPlacedZipline? placed));

        ChannelBunch export = bunches.ExportBunch();
        ChannelBunch open = bunches.OpenBunch(placed!, 100, 1);
        ChannelBunch components = PlacedZiplineBunches.ComponentExportBunch(placed!.Index);
        ChannelBunch interaction = bunches.InteractionBunch(placed.Index, 100);

        Assert.True(export.PayloadBits > 0);
        Assert.Equal(100, open.Channel);
        Assert.True(open.PayloadBits > 0);
        Assert.True(components.PayloadBits > 0);
        Assert.Equal(100, interaction.Channel);
        Assert.True(interaction.PayloadBits > 0);
    }

    [Fact]
    public void Raid_replicates_placed_zipline_to_all_nearby_players_and_closes_on_remove()
    {
        _ = TestGameData.Raid;
        ScriptedRaiders raid = new(new ScriptedPlayer());
        ScriptedPlayer deployer = raid.First;
        ScriptedPlayer other = raid.Join(OtherPlayerId);
        Vector3D start = deployer.Member.Spawn.Location;
        Vector3D end = new(start.X + 1200, start.Y, start.Z);

        raid.StandAt(deployer, start);
        raid.StandAt(other, start);

        Assert.True(deployer.Raid.TryPlaceZipline(deployer.Member, start, end, 1.0, out RaidPlacedZipline? placed));
        Assert.NotNull(placed);
        Assert.Same(placed, deployer.Raid.PlacedZiplineOf(PlacedZiplineBunches.Guid(placed.Index), interaction: false));
        Assert.Same(placed, deployer.Raid.PlacedZiplineOf(PlacedZiplineBunches.AttachInteraction(placed.Index), interaction: true));

        raid.Run(1.0);

        ChannelRange range = deployer.Raid.Channels.PlacedZiplines;
        Assert.Contains(deployer.Sent, bunch => range.Contains(bunch.Channel) && bunch.PayloadBits > 0);
        Assert.Contains(other.Sent, bunch => range.Contains(bunch.Channel) && bunch.PayloadBits > 0);

        Assert.True(deployer.Raid.PlacedZiplines.Remove(placed.Index));
        raid.Run(1.0);
        Assert.True(placed.Gone);
    }

    [Fact]
    public void ChannelLayout_allocates_dedicated_placed_ziplines_range()
    {
        ChannelLayout layout = new(4, 10, 5, 3, 12, 2, 4, 2);
        Assert.Equal(16, layout.PlacedZiplines.Count);
        Assert.Equal(layout.SignalDevices.End, layout.PlacedZiplines.First);
    }
}
