using Ares.GameDataExtract.Loot;

namespace Ares.GameDataExtract.Tests;

public sealed class LootOpenDelayTests
{
    [Fact]
    public void Seconds_uses_wait_delay_when_lid_animation_is_disabled_or_missing()
    {
        Assert.Equal(1.25, LootOpenDelay.Seconds(useLidAnimation: false, minSeconds: 0.5, lidEnd: 4.0f, waitSeconds: 1.25));
        Assert.Equal(1.25, LootOpenDelay.Seconds(useLidAnimation: true, minSeconds: 0.5, lidEnd: null, waitSeconds: 1.25));
    }

    [Fact]
    public void Seconds_uses_half_lid_end_rounded_to_seven_digits_clamped_by_minimum()
    {
        Assert.Equal(0.2, LootOpenDelay.Seconds(useLidAnimation: true, minSeconds: 0.1, lidEnd: 0.4f, waitSeconds: 9.0));
        Assert.Equal(0.5, LootOpenDelay.Seconds(useLidAnimation: true, minSeconds: 0.5, lidEnd: 0.4f, waitSeconds: 9.0));
    }
}
