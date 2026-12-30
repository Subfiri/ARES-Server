using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests;

/// <summary>Unit tests for core-mechanic rate caps, state guards, and stamina bounds (no game data required).</summary>
public sealed class CoreMechanicsGuardTests
{
    [Fact]
    public void PlayerEmotes_caps_calls_per_packet_and_counts_overflow_as_rejected()
    {
        PlayerEmotes emotes = new();

        for (int i = 0; i < 16; i++)
        {
            emotes.Select(i);
        }

        Assert.Equal(0, emotes.Rejected);

        emotes.Activate(PredictionKey.None);
        emotes.End();
        emotes.QuickReply(valid: true, broadcast: default);

        Assert.Equal(3, emotes.Rejected);
    }

    [Fact]
    public void PlayerEmotes_copy_isolates_queued_calls_and_rejected_count()
    {
        PlayerEmotes original = new();
        for (int i = 0; i < 16; i++)
        {
            original.Select(i);
        }

        PlayerEmotes copy = original.Copy();
        copy.Activate(PredictionKey.None);

        Assert.Equal(0, original.Rejected);
        Assert.Equal(1, copy.Rejected);
    }

    [Fact]
    public void StaminaProfile_recharge_share_scales_linearly_and_clamps_bounds()
    {
        StaminaProfile baseProfile = new() { CarryingLimit = 60f, RechargeWeightBuffer = 40f };

        Assert.Equal(1f, (baseProfile with { ExcessWeight = 0f }).RechargeShare);
        Assert.Equal(1f, (baseProfile with { ExcessWeight = -5f }).RechargeShare);
        Assert.Equal(0.75f, (baseProfile with { ExcessWeight = 25f }).RechargeShare, precision: 5);
        Assert.Equal(0.5f, (baseProfile with { ExcessWeight = 50f }).RechargeShare, precision: 5);
        Assert.Equal(0f, (baseProfile with { ExcessWeight = 100f }).RechargeShare);
        Assert.Equal(0f, (baseProfile with { ExcessWeight = 200f }).RechargeShare);
    }

    [Fact]
    public void StaminaProfile_recharge_share_handles_non_positive_limit_without_nan()
    {
        StaminaProfile zeroLimit = new() { CarryingLimit = 0f, RechargeWeightBuffer = 0f, ExcessWeight = 1f };

        Assert.Equal(0f, zeroLimit.RechargeShare);
        Assert.False(float.IsNaN(zeroLimit.RechargeShare));
        Assert.False(float.IsInfinity(zeroLimit.RechargeShare));
    }
}
