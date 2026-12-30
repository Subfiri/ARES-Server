using Ares.Raid.World.Loot;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Replication payload for searched-state transitions on loot containers (including reconnect/late-join).</summary>
public sealed class LootSearchValuesTests
{
    [Fact]
    public void Searched_container_replicates_opened_state_and_disables_breach_for_reconnecting_client()
    {
        LootView opened = new(CurrentInteractionState.SuccessDisabled, null, 123.5, null);

        Dictionary<string, object?> values = LootSearchValues.Interaction(opened, shown: null, holdsEverySearch: false);

        Assert.Equal((ulong)CurrentInteractionState.SuccessDisabled, values[PropertyNames.CurrentInteractionState]);
        Assert.Equal(LootInteractions.NoHoldStartedTime, values[PropertyNames.InteractionServerHoldStartedTime]);
        Assert.Equal(true, values[PropertyNames.HasBeenOpened]);
        Assert.Equal(123.5, values[PropertyNames.FirstOpenedServerTime]);
        Assert.Equal(false, values[PropertyNames.EquipRaiderToolDuringInitialization]);
        Assert.Equal(LootInteractions.OpenedHoldSeconds, values[PropertyNames.HoldDuration]);
        Assert.Equal(false, values[PropertyNames.UseAnimationContainer]);
        Assert.Equal(false, values[PropertyNames.UseWaitDelayForAnimationNonLocal]);
    }

    [Fact]
    public void Searched_container_that_holds_every_search_keeps_breach_flags_while_marking_opened()
    {
        LootView opened = new(CurrentInteractionState.SuccessIdle, null, 45.0, null);

        Dictionary<string, object?> values = LootSearchValues.Interaction(opened, shown: null, holdsEverySearch: true);

        Assert.Equal((ulong)CurrentInteractionState.SuccessIdle, values[PropertyNames.CurrentInteractionState]);
        Assert.Equal(true, values[PropertyNames.HasBeenOpened]);
        Assert.Equal(45.0, values[PropertyNames.FirstOpenedServerTime]);
        Assert.False(values.ContainsKey(PropertyNames.HoldDuration));
        Assert.False(values.ContainsKey(PropertyNames.EquipRaiderToolDuringInitialization));
    }

    [Fact]
    public void Refilled_container_clears_opened_state_only_when_client_previously_saw_it_open()
    {
        LootView previouslyOpened = new(CurrentInteractionState.SuccessDisabled, null, 10.0, null);
        LootView refilled = new(CurrentInteractionState.Idle, null, null, null);

        Dictionary<string, object?> closing = LootSearchValues.Interaction(refilled, shown: previouslyOpened, holdsEverySearch: false);
        Assert.Equal(false, closing[PropertyNames.HasBeenOpened]);
        Assert.Equal(LootInteractions.NotOpenedTime, closing[PropertyNames.FirstOpenedServerTime]);

        Dictionary<string, object?> fresh = LootSearchValues.Interaction(refilled, shown: null, holdsEverySearch: false);
        Assert.False(fresh.ContainsKey(PropertyNames.HasBeenOpened));
        Assert.False(fresh.ContainsKey(PropertyNames.FirstOpenedServerTime));
    }
}
