using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>An interaction that is over does not come back to the raider's own game once they use something else.</summary>
public sealed class EndedInteractionTests
{
    private readonly ScriptedPlayer _session = new(loadout: InventoryTests.StandardLoadout());
    private Dictionary<int, PendulumSlot> _state = [];
    private uint _frame = 30;
    private double _at = 100;

    private ShownInteractor Shown => ShownInteractor.Interactor(_state);

    [Fact]
    public void A_button_pressed_after_a_search_is_not_shown_as_the_search_again()
    {
        LootContainer container = LootTests.Cabinet(_session);
        _session.Possess();
        _state = _session.SpawnState;
        _session.Sent.Clear();
        for (int step = 0; step < 300 && (!_session.Channels.HasLoot(container.Index) || _session.Channels.LootChannelsInUse > 0); step++)
        {
            Step(container.Prompt);
        }

        // The search opens the container, and closing its menu ends it. The raider's own game goes on showing it.
        Step(container.Prompt, container.Interaction, container.Interaction);
        for (int step = 0; step < 60; step++)
        {
            Step(container.Prompt, container.Interaction);
        }

        Assert.NotNull(_session.Member.Inventory.OpenLoot);
        Assert.Equal((container.Interaction, LastInteractionEvent.Restaged), (Shown.Current, Shown.Event));
        Step(container.Prompt, 0, container.Interaction, PendulumInput.LootingMenuClosedRequest);
        Steps(container.Prompt, 0);
        Assert.Null(_session.Member.Inventory.OpenLoot);
        Assert.Equal((container.Interaction, LastInteractionEvent.Succeeded), (Shown.Current, Shown.Event));

        // The press on the door is the newest interaction: the frames that follow it no longer carry the search.
        ulong button = _session.Door.Buttons[0];
        Vector3D place = _session.Raid.Doors.PlaceOf(button)!.Value;
        Steps(place, button);
        int frames = _session.Channels.BlackboardFrames;
        Step(place, button, button);
        Assert.Equal(1, _session.Channels.DoorPresses);
        Steps(place, 0);
        Assert.True(_session.Channels.BlackboardFrames > frames);
        Assert.Equal(0UL, Shown.Current);
        Assert.Equal(LastInteractionEvent.None, Shown.Event);
    }

    private void Steps(Vector3D position, ulong focus)
    {
        for (int step = 0; step < 10; step++)
        {
            Step(position, focus);
        }
    }

    // A tenth of a second at a place, with what the client focuses and presses; keeps the state its frames leave it in.
    private void Step(Vector3D position, ulong focus = 0, ulong press = 0, int request = PendulumInput.PressRequest)
    {
        int before = _session.Channels.BlackboardFrames;
        _session.Sent.Clear();
        _session.Input(_frame, _frame + 3, press == 0 ? null : press, focus, position, request: request);
        _frame += 3;
        _session.Service(_at += 0.1);
        if (_session.Channels.BlackboardFrames > before)
        {
            _state = _session.PawnFrame(_state);
        }
    }
}
