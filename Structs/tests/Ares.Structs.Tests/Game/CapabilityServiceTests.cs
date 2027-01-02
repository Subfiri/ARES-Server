using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Game;

public sealed class CapabilityServiceTests
{
    private static readonly Vector3D s_targetLocation = new(443241.5718364244, 559493.3872920726, -39559.237033087025);

    [Fact]
    public void A_rifle_start_codes_as_official_sends_it()
    {
        CapabilityEvent start = new(CapabilityEventType.Start, 15870, s_targetLocation, WaspRifle.CapabilityId, 12);

        ActorFieldPayload payload = CapabilityService.Events([start]);

        Assert.Equal((CapabilityService.EventsField, "0300d86f6fcdf79864dab0114458b264ac301112b499665c790e350e0cc000", 244L), Hex(payload));
        Assert.Equal(start, Assert.Single(CapabilityService.ReadEvents(payload)));
    }

    [Fact]
    public void A_stop_keeps_the_start_location_and_sends_no_target()
    {
        CapabilityEvent stop = new(CapabilityEventType.Stop, 0, s_targetLocation, WaspRifle.CapabilityId, 68);

        ActorFieldPayload payload = CapabilityService.Events([stop]);

        Assert.Equal((CapabilityService.EventsField, "030064cdf79864dab0114458b264ac301112b499665c790e350e0c4004", 228L), Hex(payload));
        Assert.Equal(stop, Assert.Single(CapabilityService.ReadEvents(payload)));
    }

    [Fact]
    public void Rifle_state_changes_code_as_official_sends_them()
    {
        ActorFieldPayload windup = CapabilityService.States([new CapabilityStateChange(WaspRifle.CapabilityId, WaspRifle.States.Windup, 13)]);
        Assert.Equal((CapabilityService.StatesField, "030000040a4c03", 54L), Hex(windup));

        CapabilityStateChange[] stop =
        [
            new(WaspRifle.CapabilityId, WaspRifle.States.Cooldown, 67),
            new(WaspRifle.CapabilityId, WaspRifle.States.Idle, 69),
        ];
        ActorFieldPayload payload = CapabilityService.States(stop);
        Assert.Equal((CapabilityService.StatesField, "050000044ac4108040692902", 91L), Hex(payload));
        Assert.Equal(stop, CapabilityService.ReadStates(payload));
    }

    [Fact]
    public void Each_rifle_state_reads_from_its_official_record()
    {
        (CapabilityStatePath State, string Hex)[] records =
        [
            (WaspRifle.States.Windup, "030000040a4c03"),
            (WaspRifle.States.Ready, "030000044a8903"),
            (WaspRifle.States.Shot, "030000048ac503"),
            (WaspRifle.States.Wait, "030000044a0104"),
            (WaspRifle.States.PatternEnd, "030000048a4310"),
            (WaspRifle.States.Cooldown, "030000044a8410"),
            (WaspRifle.States.Interrupted, "03000004cac436"),
        ];
        Assert.All(records, record =>
        {
            CapabilityStateChange change = Assert.Single(CapabilityService.ReadStates(new ActorFieldPayload(CapabilityService.StatesField, Convert.FromHexString(record.Hex), 54)));
            Assert.Equal((WaspRifle.CapabilityId, record.State), (change.CapabilityId, change.State));
        });
    }

    [Fact]
    public void State_paths_of_any_depth_read_back_as_written()
    {
        CapabilityStateChange[] changes =
        [
            new(0, new CapabilityStatePath([]), 1),
            new(1, new CapabilityStatePath([7]), 2),
            new(2, new CapabilityStatePath([8, 3, 255]), 3),
            new(3, new CapabilityStatePath([.. Enumerable.Repeat((byte)9, CapabilityStatePath.MaxLevels)]), 4),
        ];

        Assert.Equal(changes, CapabilityService.ReadStates(CapabilityService.States(changes)));
        Assert.NotEqual(new CapabilityStatePath([8, 3]), new CapabilityStatePath([8, 6]));
        Assert.Equal("8/3", new CapabilityStatePath([8, 3]).ToString());
    }

    [Fact]
    public void A_procedural_activation_leaves_out_capability_zero()
    {
        ProceduralActivationCall activation = new(WaspRifle.CapabilityId, 122, 1621);

        ActorFieldPayload payload = CapabilityService.Activation(activation);

        Assert.Equal((CapabilityService.ProceduralActivationField, "eaad3200", 27L), Hex(payload));
        Assert.Equal(activation, CapabilityService.ReadActivation(payload));
        ProceduralActivationCall negative = new(253, 0, -2);
        Assert.Equal(negative, CapabilityService.ReadActivation(CapabilityService.Activation(negative)));
    }

    [Fact]
    public void Blocks_carry_one_call_addressed_among_thirteen_fields()
    {
        CapabilityEvent start = new(CapabilityEventType.Start, 12808, new Vector3D(496969.6251596643, 581831.3750586829, -41112.30131558694), 1, 0);
        ActorContentBlock events = CapabilityService.Block(CapabilityService.Events([start]));
        Assert.Equal(("922e30008011c8e4da298026551e4112b107c08ec12141f69560a40913e4c00100", 264L, false),
            (Convert.ToHexStringLower(events.Payload), events.PayloadBits, events.HasRepLayout));

        ActorContentBlock states = CapabilityService.Block(CapabilityService.States([new CapabilityStateChange(1, new CapabilityStatePath([8, 3]), 1)]));
        Assert.Equal(("c336002040200c0400", 66L), (Convert.ToHexStringLower(states.Payload), states.PayloadBits));

        ActorFieldPayload read = Assert.Single(CapabilityService.ReadBlock(events));
        Assert.Equal(start, Assert.Single(CapabilityService.ReadEvents(read)));
    }

    [Theory]
    [InlineData(0, 194)]
    [InlineData(5, 202)]
    public void A_target_location_names_its_capability_and_the_whole_place(byte capability, int bits)
    {
        ActorFieldPayload call = CapabilityService.TargetLocation(capability, s_targetLocation);
        Assert.Equal((CapabilityService.TargetLocationField, bits), (call.Index, call.PayloadBits));
        Assert.Equal((capability, s_targetLocation), CapabilityService.ReadTargetLocation(call));
        Assert.Throws<InvalidPacketException>(() => CapabilityService.TargetLocation(capability, new Vector3D(double.NaN, 0, 0)));
    }

    [Theory]
    [InlineData(0, CapabilityTargetEventType.Warning, 196)]
    [InlineData(0, CapabilityTargetEventType.Shot, 199)]
    [InlineData(5, CapabilityTargetEventType.Shot, 207)]
    public void A_target_event_names_its_capability_what_happens_and_the_whole_place(byte capability, CapabilityTargetEventType type, int bits)
    {
        ActorFieldPayload call = CapabilityService.TargetEvent(capability, type, 0, s_targetLocation);
        Assert.Equal((CapabilityService.TargetEventField, bits), (call.Index, call.PayloadBits));
        Assert.Equal((capability, type, 0UL, s_targetLocation), CapabilityService.ReadTargetEvent(call));
    }

    [Theory]
    [InlineData(CapabilityTargetEventType.Shot, true)]
    [InlineData(CapabilityTargetEventType.UseTarget, false)]
    public void A_target_event_can_name_a_target_with_a_place_or_without(CapabilityTargetEventType type, bool placed)
    {
        Vector3D? place = placed ? s_targetLocation : null;
        ActorFieldPayload call = CapabilityService.TargetEvent(2, type, 15870, place);
        Assert.Equal(placed ? CapabilityService.TargetEventField : CapabilityService.PlacelessTargetEventField, call.Index);
        Assert.Equal(((byte)2, type, 15870UL, place), CapabilityService.ReadTargetEvent(call));
    }

    [Fact]
    public void A_barrage_has_a_middle_and_an_end_to_its_warnings()
    {
        ActorFieldPayload centre = CapabilityService.EffectCentre(0, s_targetLocation);
        Assert.Equal((CapabilityService.EffectCentreField, 194), (centre.Index, centre.PayloadBits));
        Assert.Equal(((byte)0, s_targetLocation), CapabilityService.ReadEffectCentre(centre));
        Assert.Throws<InvalidPacketException>(() => CapabilityService.ReadTargetLocation(centre));
        Assert.Equal((CapabilityService.WarningsOverField, "00", 1L), Hex(CapabilityService.WarningsOver(0)));
        Assert.Equal((CapabilityService.WarningsOverField, "0b00", 9L), Hex(CapabilityService.WarningsOver(5)));
    }

    [Fact]
    public void The_calls_of_the_service_are_numbered_by_name()
    {
        string[] calls =
        [
            "Multicast_MultiStagedTargetEventWindupsFinished", "Multicast_ProceduralActivation", "Multicast_MultiStagedTargetEvent", "Multicast_CustomCapabilityActivationEvent",
            "Multicast_MultiStagedTargetEvent_WithLocation", "Multicast_MultiStagedEffectCentre",
        ];

        string[] sorted = [.. calls.Select(call => call.ToLowerInvariant()).Order(StringComparer.Ordinal)];
        Assert.Equal(
            [CapabilityService.CustomActivationField, CapabilityService.EffectCentreField, CapabilityService.PlacelessTargetEventField, CapabilityService.TargetEventField,
                CapabilityService.WarningsOverField, CapabilityService.ProceduralActivationField],
            new[] { calls[3], calls[5], calls[2], calls[4], calls[0], calls[1] }.Select(call => CapabilityService.CustomActivationField + Array.IndexOf(sorted, call.ToLowerInvariant())));
    }

    [Fact]
    public void Malformed_calls_are_refused()
    {
        Assert.Throws<ArgumentException>(() => CapabilityService.Events([]));
        Assert.Throws<InvalidPacketException>(() => CapabilityService.States([new CapabilityStateChange(0, new CapabilityStatePath(new byte[CapabilityStatePath.MaxLevels + 1]), 0)]));
        Assert.Throws<InvalidPacketException>(() => CapabilityService.Events([new CapabilityEvent((CapabilityEventType)4, 0, default, 0, 0)]));
        Assert.Throws<InvalidPacketException>(() => CapabilityService.ReadStates(CapabilityService.Activation(new ProceduralActivationCall(0, 1, 1))));

        BitWriter trailing = new();
        new ProceduralActivationCall(0, 1, 1).Write(trailing);
        trailing.WriteBit(true);
        Assert.Throws<InvalidPacketException>(() => CapabilityService.ReadActivation(new ActorFieldPayload(CapabilityService.ProceduralActivationField, trailing.ToArray(), trailing.Length)));
    }

    private static (int Field, string Hex, long Bits) Hex(ActorFieldPayload payload) => (payload.Index, Convert.ToHexStringLower(payload.Payload), payload.PayloadBits);
}
