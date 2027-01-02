using Ares.GameDataExtract.Blueprints;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.World;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>What door Blueprints do when their doors are unlocked, read from made-up Blueprints.</summary>
public sealed class DoorUnlockEventReaderTests
{
    private const string Door = "/Game/Doors/BP_Gate";
    private const string Child = "/Game/Doors/BP_GateChild";
    private const string BoundFunction = "BndEvt__BP_Gate";
    private const string UnlockedForClients = "OnInteractionEndedSuccessfully_Client";

    // Export indices of the Blueprint: its class, its event or bound function, and its event graph.
    private const int EventExport = 1;
    private const int GraphExport = 2;

    // Name-map indices: the package path and the names of the class, the event, the graph and the bindings come first.
    private const int Event = 2;
    private const int Open = 5;
    private const int SetEnabled = 6;
    private const int Exterior = 7;
    private const int Interior = 8;
    private const int UnlockButton = 9;
    private const int Unlocked = 10;
    private const int ClientUnlocked = 11;

    private static readonly PackageObjectIndex s_function = PackageObjectIndex.FromScriptPath("/Script/CoreUObject.Function");
    private static readonly PackageObjectIndex s_blueprint = PackageObjectIndex.FromScriptPath("/Script/Engine.BlueprintGeneratedClass");
    private static readonly PackageObjectIndex s_bindings = PackageObjectIndex.FromScriptPath(ComponentDelegateBindings.ClassPath);
    private static readonly PackageObjectIndex s_delay = PackageObjectIndex.FromScriptPath(DoorUnlockEvent.Delay);

    private static FunctionBytes Pop => FunctionBytes.Of(ScriptToken.PopExecutionFlow);

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void A_door_opens_for_good_when_its_event_opens_it_and_turns_both_buttons_off(bool opens, bool bothButtons, bool forGood)
    {
        FunctionBytes[] body = [.. opens ? [CallOpen()] : (FunctionBytes[])[], TurnOff(Exterior), .. bothButtons ? [TurnOff(Interior)] : (FunctionBytes[])[]];

        Assert.Equal(forGood, OpensForGood(Door, body));
        Assert.Equal(forGood, OpensForGood(Door, body, (UnlockButton, Unlocked)));
    }

    [Fact]
    public void A_blueprint_does_what_the_one_it_derives_from_does()
    {
        FunctionBytes[] body = [CallOpen(), TurnOff(Exterior), TurnOff(Interior)];

        Assert.True(OpensForGood(Child, body));
        Assert.True(OpensForGood(Child, body, (UnlockButton, Unlocked)));
    }

    /// <summary>The unlock button tells clients apart from the server, and the other buttons have the same events.</summary>
    [Theory]
    [InlineData(UnlockButton, ClientUnlocked)]
    [InlineData(Exterior, Unlocked)]
    public void Only_what_is_bound_to_the_unlocking_itself_counts(int button, int boundEvent) =>
        Assert.False(OpensForGood(Door, [CallOpen(), TurnOff(Exterior), TurnOff(Interior)], (button, boundEvent)));

    [Fact]
    public void What_comes_after_a_wait_is_followed()
    {
        // The graph goes on past the end of the statements that start the wait.
        int next = FunctionBytes.Of(ScriptToken.Nothing).InMemory + CallOpen().InMemory + Wait(0).InMemory + Pop.InMemory;

        Assert.True(OpensForGood(Door, [CallOpen(), Wait(next), Pop, TurnOff(Exterior), TurnOff(Interior), Pop], (UnlockButton, Unlocked)));
        Assert.False(OpensForGood(Door, [CallOpen(), Wait(next), Pop, TurnOff(Exterior), Pop, TurnOff(Interior)], (UnlockButton, Unlocked)));
    }

    [Fact]
    public void A_button_that_is_turned_on_still_works() =>
        Assert.False(OpensForGood(Door, [CallOpen(), Turn(Exterior, ScriptToken.False), Turn(Interior, ScriptToken.True)]));

    [Fact]
    public void What_comes_after_a_decision_is_not_followed()
    {
        // Whether the door opens then depends on something the event does not say.
        FunctionBytes decision = FunctionBytes.Of(ScriptToken.JumpIfNot, FunctionBytes.Int32(0), FunctionBytes.Local(Exterior));

        Assert.False(OpensForGood(Door, [decision, CallOpen(), TurnOff(Exterior), TurnOff(Interior)]));
    }

    [Fact]
    public void A_blueprint_without_the_event_changes_nothing()
    {
        CookedPackage package = CookedPackage.Parse(SyntheticArchives.Package(Door, [("BP_Gate_C", PackageObjectIndex.Null, s_blueprint, 1, [])]));

        Assert.False(new DoorUnlockEventReader(new PackageCache(_ => null, _ => null)).OpensForGood(new ExportRef(package, package.Exports[0])));
    }

    [Fact]
    public void A_door_opens_only_from_inside_when_its_start_turns_off_just_the_button_outside()
    {
        Assert.True(OnlyFromInside(Door, TurnOff(Exterior)));
        Assert.True(OnlyFromInside(Child, TurnOff(Exterior)));
        Assert.False(OnlyFromInside(Door, TurnOff(Exterior), TurnOff(Interior)));
        Assert.False(OnlyFromInside(Door, TurnOff(Interior)));
        Assert.False(OnlyFromInside(Door, Turn(Exterior, ScriptToken.True)));
    }

    private static FunctionBytes CallOpen() => FunctionBytes.Of(ScriptToken.LocalVirtualFunction, FunctionBytes.Name(Open), FunctionBytes.Of(ScriptToken.EndFunctionParameters));

    private static FunctionBytes TurnOff(int button) => Turn(button, ScriptToken.False);

    // button.SetEnabled_Server(enabled, false)
    private static FunctionBytes Turn(int button, ScriptToken enabled) =>
        FunctionBytes.Of(ScriptToken.Context, FunctionBytes.Of(ScriptToken.InstanceVariable, FunctionBytes.Field(button)), FunctionBytes.Int32(0), FunctionBytes.Field(),
            FunctionBytes.Of(ScriptToken.VirtualFunction, FunctionBytes.Name(SetEnabled), FunctionBytes.Of(enabled), FunctionBytes.Of(ScriptToken.False), FunctionBytes.Of(ScriptToken.EndFunctionParameters)));

    // Delay(this, 0.2, (next, …)), after which the graph goes on at next.
    private static FunctionBytes Wait(int next) =>
        FunctionBytes.Call(-1, FunctionBytes.Of(ScriptToken.Self), FunctionBytes.Float(0.2f),
            FunctionBytes.Of(ScriptToken.StructConstant, FunctionBytes.Object(0), FunctionBytes.Int32(0),
                FunctionBytes.Of(ScriptToken.SkipOffsetConstant, FunctionBytes.Int32(next)), FunctionBytes.Of(ScriptToken.Self), FunctionBytes.Of(ScriptToken.EndStructConstant)));

    // Reads the Blueprint, or one that derives from it, whose event graph jumps back to the body from the place its event
    // enters it at, or the function it binds to an event of one of its components.
    private static bool OpensForGood(string type, FunctionBytes[] body, (int Component, int Event)? bound = null)
    {
        (DoorUnlockEventReader reader, ExportRef blueprint) = Blueprint(type, body, bound is null ? DoorUnlockEvent.LockStateChanged : BoundFunction, bound);
        return reader.OpensForGood(blueprint);
    }

    // The same for a Blueprint whose event is that of the door's start.
    private static bool OnlyFromInside(string type, params FunctionBytes[] body)
    {
        (DoorUnlockEventReader reader, ExportRef blueprint) = Blueprint(type, body, DoorStartEvent.Started, null);
        return reader.OnlyFromInside(blueprint);
    }

    private static (DoorUnlockEventReader Reader, ExportRef Blueprint) Blueprint(string type, FunctionBytes[] body, string function, (int Component, int Event)? bound)
    {
        FunctionBytes first = FunctionBytes.Of(ScriptToken.Nothing);
        FunctionBytes[] end = FunctionBytes.End;
        int entry = first.InMemory + body.Sum(statement => statement.InMemory) + end[0].InMemory;
        FunctionBytes[] graph = [first, .. body, end[0], FunctionBytes.Of(ScriptToken.Jump, FunctionBytes.Int32(first.InMemory)), end[1]];
        FunctionBytes call = FunctionBytes.Of(ScriptToken.LocalFinalFunction, FunctionBytes.Object(GraphExport + 1),
            FunctionBytes.Of(ScriptToken.IntConstant, FunctionBytes.Int32(entry)), FunctionBytes.Of(ScriptToken.EndFunctionParameters));
        FunctionBytes argument = FunctionBytes.Of(ScriptToken.LetValueOnPersistentFrame, FunctionBytes.Field(Open), FunctionBytes.Local(Open));
        PackageObjectIndex owner = PackageObjectIndex.FromExport(0);
        CookedPackage door = CookedPackage.Parse(SyntheticArchives.Package(Door,
            [
                ("BP_Gate_C", PackageObjectIndex.Null, s_blueprint, 1, []),
                (function, owner, s_function, 0, FunctionBytes.Export([], [argument, call, .. end])),
                ("ExecuteUbergraph_BP_Gate", owner, s_function, 0, FunctionBytes.Export([], graph)),
                ("ComponentDelegateBinding_0", owner, s_bindings, 0, Bindings(bound)),
            ],
            imports: [s_delay],
            extraNames: [DoorUnlockEvent.Open, DoorUnlockEvent.SetEnabled, .. DoorClasses.InteractionComponents, DoorClasses.UnlockInteractionComponent, DoorUnlockEvent.Unlocked, UnlockedForClients]));
        Assert.Equal(function, door.Exports[EventExport].Name);
        CookedPackage child = CookedPackage.Parse(SyntheticArchives.Package(Child, [("BP_GateChild_C", PackageObjectIndex.Null, s_blueprint, 2, [])],
            importedPackages: [Door], importedHashes: [1], supers: new Dictionary<int, PackageObjectIndex> { [0] = SyntheticLevels.Import(0) }));
        CookedPackage read = type == Door ? door : child;
        PackageCache packages = new(path => path == Door ? door : null, index => index == s_delay ? DoorUnlockEvent.Delay : null);
        return (new DoorUnlockEventReader(packages), new ExportRef(read, read.Exports[0]));
    }

    // The list of what the Blueprint binds: nothing, or its function to an event of a component.
    private static byte[] Bindings((int Component, int Event)? bound)
    {
        byte[] binding = bound is { } to
            ? [.. PropertyBlocks.Header(0, 1, 2), .. PropertyBlocks.Name(to.Component), .. PropertyBlocks.Name(to.Event), .. PropertyBlocks.Name(Event)]
            : [];
        return [.. PropertyBlocks.Header(0), .. BitConverter.GetBytes(bound is null ? 0 : 1), .. binding, 0, 0, 0, 0];
    }
}
