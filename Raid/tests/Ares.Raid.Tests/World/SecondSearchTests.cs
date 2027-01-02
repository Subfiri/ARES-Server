using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>
/// A raider searches one container and then another. Their own game already plays the second search when it opens, and numbers it
/// one on from the interactions its last frame told of. The frame that brings the contents has to give it that number, whatever
/// the raider did in between: with another one the game ends its search and shows nothing but the raider's own inventory.
/// </summary>
public sealed class SecondSearchTests
{
    private const double Tick = PawnBlackboard.TickSeconds;
    private const sbyte Ahead = PendulumInput.MovementAxisMaximum;
    private const int Press = PendulumInput.PressRequest;

    private readonly ulong _button;
    private readonly Vector3D _start;
    private ScriptedPlayer _session = null!;
    private Dictionary<int, PendulumSlot> _state = [];
    private uint _frame;
    private double _at;
    private Vector3D _place;
    private ulong _focus;
    private bool _pressed;
    private bool _gotFrame;

    // Whether the raider moves as the raid has it; before, they stand at the first container.
    private bool _moves;

    /// <summary>The raids take place on a floor beside a door.</summary>
    public SecondSearchTests()
    {
        ScriptedPlayer session = new();
        _button = session.Door.Buttons[0];
        _start = session.Raid.Doors.PlaceOf(_button)!.Value;
    }

    private CharacterState Character => _session.Channels.SimulatedCharacter!.Value;

    private ulong Interactions => ShownInteractor.Interactor(_state).Sequence;

    private ulong ContainerShown
    {
        get
        {
            PendulumSlot inventory = _state[InventoryBlackboard.Slot];
            return PendulumCodec.Integer(PendulumRegistry.Descriptors[inventory.DescriptorId!.Value].Fields[InventoryBlackboard.CurrentContainerIdField], inventory.Value);
        }
    }

    [Theory]
    [InlineData("turning to it")]
    [InlineData("using a door")]
    [InlineData("breaking off a search")]
    [InlineData("a teleport")]
    [InlineData("a jump")]
    [InlineData("a roll")]
    [InlineData("a slide")]
    [InlineData("a sprint")]
    [InlineData("changing guns")]
    public void The_second_container_opens_as_the_search_the_raiders_game_already_plays_after(string between)
    {
        // Played once to see where the raider ends up, which is where the second container is then.
        SearchOneAnd(between, _start);
        LootContainer second = SearchOneAnd(between, _place);

        Step(second.Interaction, second.Interaction);
        ulong own = Interactions + 1;
        ulong shown = ContainerShown;
        ChannelBunch screen = Bunches.Actor(ChannelLayout.Pawn,
            _session.Raid.State.InteractorCall(_session.Player, FunctionNames.ClientOpenUiInteractionScreen, second.Interaction, second.InteractionClass).Write);
        int opened = StepsUntil(() => _session.Sent.Any(bunch => bunch.Channel == screen.Channel && bunch.PayloadBits == screen.PayloadBits
            && bunch.Payload.AsSpan().SequenceEqual(screen.Payload)));
        Assert.InRange(opened * Tick, second.Class.AlignmentSeconds + second.Class.HoldSeconds - Tick, second.Class.AlignmentSeconds + second.Class.HoldSeconds + (2 * Tick));

        // What is inside comes with the very next frame.
        Assert.Equal(1, StepsUntil(() => _gotFrame));
        Assert.NotEqual(shown, ContainerShown);
        ShownInteractor search = ShownInteractor.Interactor(_state);
        Assert.Equal((second.Interaction, LastInteractionEvent.Restaged, own), (search.Current, search.Event, search.Sequence));
    }

    // A new raid in which the raider searches a container, closes it and does something, ending up at the second container with
    // nothing pressed. Returns that container.
    private LootContainer SearchOneAnd(string between, Vector3D secondAt)
    {
        _session = new ScriptedPlayer(loadout: WeaponTests.WithWeapons(secondary: TestGameData.Items.FerroI.AssetId), collision: ArcWreckLootTests.Floor(_start));
        LootContainerClass type = LootTests.Cabinet(_session).Class;
        LootContainer first = _session.Raid.Loot.Spawn(type, _start, default)!;
        LootContainer second = _session.Raid.Loot.Spawn(type, secondAt, default)!;
        _session.Possess();
        _state = _session.SpawnState;
        (_frame, _at, _place, _focus, _pressed, _moves) = (30, 100, _start, 0, false, false);

        // Until the client has the containers and the raider may use them.
        Steps((int)(25 / Tick));
        Assert.True(_session.Channels.HasLoot(first.Index) && _session.Channels.HasLoot(second.Index));
        Step(first.Interaction, first.Interaction);
        StepsUntil(() => _gotFrame && _session.Member.Inventory.OpenLoot is not null);
        Step(first.Interaction, first.Interaction, PendulumInput.LootingMenuClosedRequest);
        Steps(10);
        Assert.Null(_session.Member.Inventory.OpenLoot);
        _moves = true;
        switch (between)
        {
            case "turning to it":
                // The press comes with the first look at it.
                return second;
            case "using a door":
                _focus = _button;
                Steps(5);
                Step(_button, _button);
                Assert.Equal(1, _session.Channels.DoorPresses);
                break;
            case "breaking off a search":
                _focus = second.Interaction;
                Steps(5);
                Step(_focus, _focus);
                Steps(5);
                StepsUntil(() => _session.Channels.CancelledSearches > 0, Ahead);
                _focus = 0;
                break;
            case "a teleport":
                Assert.Equal(AdminRefusal.None, _session.Channels.Teleport(_start, 0));
                break;
            case "a jump":
                Step(_focus, buttons: MovementButtons.Jump);
                StepsUntil(() => Character.Body is { Airborne: true });
                StepsUntil(() => Character.Body is { Airborne: false });
                break;
            case "a roll":
                Step(_focus, forward: Ahead, buttons: MovementButtons.DodgeRoll);
                StepsUntil(() => Character.Rolling);
                StepsUntil(() => !Character.Rolling);
                break;
            case "a slide":
                Sprint();
                Step(_focus, forward: Ahead, buttons: MovementButtons.Sprint | MovementButtons.Crouch);
                StepsUntil(() => Character.Stance == CharacterStance.Slide);
                StepsUntil(() => Character.Stance != CharacterStance.Slide);
                break;
            case "a sprint":
                Sprint();
                break;
            case "changing guns":
                _session.Equip(_frame + 1, _session.Player.HeldItems[_session.Member.Inventory.Containers[_session.Member.Inventory.Loadout].Items[InventoryBlackboard.Firearm2Slot]!.Id], 1);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(between), between, null);
        }

        // Until the raider stands still, the client has the frames of it and may use the container.
        Steps(5);
        StepsUntil(() => Character.Velocity == default);
        _focus = second.Interaction;
        Steps(5);
        return second;
    }

    private void Sprint()
    {
        for (int step = 0; step < 30; step++)
        {
            Step(_focus, forward: Ahead, buttons: MovementButtons.Sprint);
        }

        Assert.True(Character.Velocity.X != 0 || Character.Velocity.Y != 0);
    }

    private void Steps(int count)
    {
        for (int step = 0; step < count; step++)
        {
            Step(_focus);
        }
    }

    private int StepsUntil(Func<bool> reached, sbyte? forward = null)
    {
        for (int step = 1; step < 400; step++)
        {
            Step(_focus, forward: forward);
            if (reached())
            {
                return step;
            }
        }

        throw new InvalidOperationException("It never came to that");
    }

    // One tick of the raider's game, which goes on from the state of the frame it gets.
    private void Step(ulong focus, ulong press = 0, int request = Press, sbyte? forward = null, MovementButtons buttons = MovementButtons.None)
    {
        int before = _session.Channels.BlackboardFrames;
        _session.Sent.Clear();
        _focus = focus;
        if (_moves)
        {
            _place = _session.NextPosition;
        }

        // The input after a press is told from the one before it: the button is let go.
        _session.Input(_pressed ? _frame - 1 : _frame, _frame + 1, press == 0 ? null : press, _focus, _place, request: request, forward: forward, buttons: buttons);
        _pressed = press != 0;
        _frame++;
        _session.Service(_at += Tick);
        _gotFrame = _session.Channels.BlackboardFrames > before;
        if (_gotFrame)
        {
            _state = _session.PawnFrame(_state);
        }
    }
}
