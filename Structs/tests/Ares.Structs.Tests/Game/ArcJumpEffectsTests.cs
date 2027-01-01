using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Game;

/// <summary>The take-off and the landing of an ARC that walks, as its clients are told of them.</summary>
public sealed class ArcJumpEffectsTests
{
    private const int TagBits = 15;
    private const ulong Body = 15630;

    // The vectors' network tags (GameplayCue.Ability.Jump.Takeoff and GameplayCue.Ability.Jump.Impact).
    private static readonly NetGameplayTag s_takeoff = new(5070, TagBits);
    private static readonly NetGameplayTag s_impact = new(5069, TagBits);

    [Fact]
    public void A_take_off_attaches_to_the_body_as_official_sends_it() =>
        AssertCodes("3b4f52201800207ca8831e", 85, ArcJumpEffects.Takeoff(s_takeoff, Body, 450));

    [Fact]
    public void A_landing_is_at_a_place_as_official_sends_it() =>
        AssertCodes("374f52011800207c088b7bc164db6d3532920f", 148, ArcJumpEffects.Impact(s_impact, new Vector3D(498680.8, 569285.4, -44975.7), 450));

    private static void AssertCodes(string hex, long bits, GameplayCueExecutedCall call)
    {
        ActorFieldPayload payload = call.ToPayload();
        Assert.Equal((hex, bits), (Convert.ToHexStringLower(payload.Payload), payload.PayloadBits));

        GameplayCueExecutedCall read = GameplayCueExecutedCall.Read(payload, TagBits);
        Assert.Equal((call.CueTag, call.Parameters.RawMagnitude, call.Parameters.AttachedTo), (read.CueTag, read.Parameters.RawMagnitude, read.Parameters.AttachedTo));
        Assert.Equal((call.Parameters.Location.X, call.Parameters.Location.Z), (Math.Round(read.Parameters.Location.X, 1), Math.Round(read.Parameters.Location.Z, 1)));
    }
}
