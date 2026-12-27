using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class ObservedShieldTests
{
    [Fact]
    public void Observer_receives_another_players_equipped_shield_on_their_health_component()
    {
        ScriptedPlayer target = new(loadout: ShieldTests.WithShield());
        ScriptedPlayer observer = new(target, 43);
        target.Possess();
        observer.Possess();

        // Advance both players so observer opens and finishes linking target's pawn.
        double now = 100;
        for (uint frame = 30; frame < 45; frame++, now += 0.1)
        {
            target.Input(frame, frame + 1, position: target.Member.Spawn.Location);
            observer.Input(frame, frame + 1, position: observer.Member.Spawn.Location);
            target.Service(now);
            observer.Service(now);
        }

        List<StableSubobjectContent> contents = [];
        foreach (ChannelBunch bunch in observer.Sent.Where(bunch => bunch is { Opened: false, PackageExports: false } && bunch.Channel != 6 && bunch.PayloadBits > 2 && (bunch.Payload[0] & 2) == 0))
        {
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            reader.ReadBits(2);
            if (NetGuid.Read(reader) == target.Player.Health)
            {
                contents.Add(StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)));
            }
        }

        Assert.NotEmpty(contents);
        Dictionary<string, object?> values = ShieldTests.ShieldProperties(observer, contents[0].Content);
        Assert.Equal(40.0, values[$"{PropertyNames.Armor}.{PropertyNames.Health}"]);
        Assert.Equal(40.0, values[$"{PropertyNames.Armor}.{PropertyNames.CurrentMaxArmor}"]);
    }
}
