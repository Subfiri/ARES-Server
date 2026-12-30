using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class TetherLinkBunchesTests
{
    private static readonly ReplicationContext s_replication = new(
        GameReplication.Catalog,
        [KnownEnums.NetRole],
        new Dictionary<ulong, string>());

    [Fact]
    public void Export_bunch_exports_rope_niagara_system_and_sounds()
    {
        TetherLinkBunches bunches = new(s_replication);
        ChannelBunch export = bunches.ExportBunch();

        Assert.Equal(0, export.Channel);
        Assert.True(export.Payload.Length > 0);
        Assert.NotEqual(TetherLinkBunches.VisualSystemObjectGuid, TetherLinkBunches.SoundsObjectGuid);
    }

    [Fact]
    public void Tethers_bunch_encodes_attach_update_and_break()
    {
        TetherLinkBunches bunches = new(s_replication);
        const int Channel = 13;

        ActiveTether attached = new(
            Target: 42,
            Anchor: new Vector3D(100, 200, 300),
            RestLength: 50,
            BreakLength: 1010,
            ExpiresAt: 11,
            Springiness: 0.75,
            LinkId: 1,
            CreatedAt: 10,
            EndLocation: new Vector3D(250, 200, 300),
            LuckPercentage: 1);

        ActiveTether moved = attached with { EndLocation = new Vector3D(500, 200, 300) };

        ChannelBunch attachBunch = bunches.TethersBunch(Channel, [attached]);
        ChannelBunch updateBunch = bunches.TethersBunch(Channel, [moved]);
        ChannelBunch breakBunch = bunches.TethersBunch(Channel, []);

        Assert.Equal(Channel, attachBunch.Channel);
        Assert.Equal(Channel, updateBunch.Channel);
        Assert.Equal(Channel, breakBunch.Channel);

        Assert.True(attachBunch.Payload.Length > breakBunch.Payload.Length);
        Assert.False(attachBunch.Payload.AsSpan().SequenceEqual(updateBunch.Payload));
        Assert.False(attachBunch.Payload.AsSpan().SequenceEqual(breakBunch.Payload));
    }
}
