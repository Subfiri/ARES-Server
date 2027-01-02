using System.Collections.Immutable;
using Ares.GameDataExtract.Blueprints;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads what a door Blueprint does when the door is unlocked: its event (<see cref="DoorUnlockEvent.LockStateChanged"/>)
/// and each function it binds to its unlock button (<see cref="DoorUnlockEvent.Unlocked"/>) start the Blueprint's event
/// graph at one place, and the statements from there are followed, past a wait too, as long as nothing decides between them.
/// The same way it reads what the Blueprint does when its door starts (<see cref="DoorStartEvent"/>).
/// </summary>
/// <param name="packages">The game's packages.</param>
internal sealed class DoorUnlockEventReader(PackageCache packages)
{
    private const int MaxClassDepth = 32;
    private const int MaxStatements = 64;

    private static readonly PackageObjectIndex s_bindings = PackageObjectIndex.FromScriptPath(ComponentDelegateBindings.ClassPath);

    /// <summary>Whether a door of the Blueprint class <paramref name="blueprint"/> opens by itself once it is unlocked and then has no open/close buttons any more.</summary>
    /// <exception cref="InvalidDataException">The event, a function bound to the unlock button or their graph does not decode.</exception>
    public bool OpensForGood(ExportRef blueprint)
    {
        ExportRef? type = blueprint;
        bool overridden = false;
        for (int depth = 0; depth < MaxClassDepth && type is { } current; depth++)
        {
            // The event of a class replaces that of the one it derives from; what that one binds to the button still runs.
            ZenExport? changed = overridden ? null : current.Package.Child(current.Export.Index, DoorUnlockEvent.LockStateChanged);
            overridden |= changed is not null;
            if (BoundToUnlock(current).Prepend(changed).OfType<ZenExport>().Any(function => OpensForGood(Statements(new ExportRef(current.Package, function)))))
            {
                return true;
            }

            type = packages.Resolve(current.Package, current.Export.Super);
        }

        return type is null ? false : throw new InvalidDataException($"{blueprint.Path}: the class chain is too long");
    }

    /// <summary>Whether a door of the Blueprint class <paramref name="blueprint"/> turns its button outside off at the start, but not the one inside.</summary>
    /// <exception cref="InvalidDataException">The start event or its graph does not decode.</exception>
    public bool OnlyFromInside(ExportRef blueprint)
    {
        ExportRef? type = blueprint;
        for (int depth = 0; depth < MaxClassDepth && type is { } current; depth++)
        {
            if (current.Package.Child(current.Export.Index, DoorStartEvent.Started) is { } started)
            {
                ImmutableArray<ScriptExpression> statements = Statements(new ExportRef(current.Package, started));
                return statements.Any(statement => Disables(statement, DoorClasses.ExteriorInteractionComponent))
                    && !statements.Any(statement => Disables(statement, DoorClasses.InteriorInteractionComponent));
            }

            type = packages.Resolve(current.Package, current.Export.Super);
        }

        return type is null ? false : throw new InvalidDataException($"{blueprint.Path}: the class chain is too long");
    }

    private static bool OpensForGood(IReadOnlyList<ScriptExpression> statements)
    {
        return statements.Any(statement => IsCall(statement, DoorUnlockEvent.Open))
            && DoorClasses.InteractionComponents.All(button => statements.Any(statement => Disables(statement, button)));
    }

    private static bool IsCall(ScriptExpression expression, string function) =>
        expression.Token is ScriptToken.VirtualFunction or ScriptToken.LocalVirtualFunction && expression.Value is string name && name == function;

    // button.SetEnabled_Server(false, …)
    private static bool Disables(ScriptExpression statement, string button)
    {
        return statement is { Token: ScriptToken.Context, Operands: [{ Token: ScriptToken.InstanceVariable, Value: string variable }, { } call] }
            && variable == button && IsCall(call, DoorUnlockEvent.SetEnabled) && call.Operands is [{ Token: ScriptToken.False }, ..];
    }

    // The functions a Blueprint class itself binds to its unlock button, for when someone unlocked the door.
    private static IEnumerable<ZenExport> BoundToUnlock(ExportRef type)
    {
        CookedPackage package = type.Package;
        return
            from export in package.ChildrenOf(type.Export.Index)
            where export.Class == s_bindings
            from binding in PropertyReader.ReadExport(package, export, ComponentDelegateBindings.Schema, ItemSources.ExportTrailer)
                .Get<object[]>(ComponentDelegateBindings.Bindings, []).Cast<PropertyBag>()
            where binding.Get<string>(ComponentDelegateBindings.Component) == DoorClasses.UnlockInteractionComponent
                && binding.Get<string>(ComponentDelegateBindings.Event) == DoorUnlockEvent.Unlocked
            let function = binding.Get<string>(ComponentDelegateBindings.Function)
            select package.Child(type.Export.Index, function) ?? throw new InvalidDataException($"{type.Path} has no function {function}");
    }

    /// <summary>What the event <paramref name="function"/> runs in the event graph, up to the first statement that decides something, and what follows its waits.</summary>
    private ImmutableArray<ScriptExpression> Statements(ExportRef function)
    {
        (int Graph, int Entry) call = BlueprintFunction.Read(function)
            .Select(statement => statement is { Token: ScriptToken.LocalFinalFunction, Value: ScriptReference graph, Operands: [{ Token: ScriptToken.IntConstant, Value: int entry }, ..] }
                ? (graph.Value, entry)
                : (0, 0))
            .FirstOrDefault(found => found.Item1 != 0);
        ExportRef graph = packages.Reference(function.Package, call.Graph) ?? throw new InvalidDataException($"{function.Path} does not start an event graph");
        ImmutableArray<ScriptExpression> script = BlueprintFunction.Read(graph);
        ImmutableArray<ScriptExpression>.Builder run = ImmutableArray.CreateBuilder<ScriptExpression>();
        int at = call.Entry;
        int? afterWait = null;
        for (int count = 0; count < MaxStatements; count++)
        {
            int index = script.Select(statement => statement.Offset).ToList().IndexOf(at);
            if (index < 0)
            {
                throw new InvalidDataException($"{graph.Path} has no statement at {at}");
            }

            ScriptExpression statement = script[index];
            switch (statement.Token)
            {
                case ScriptToken.Jump:
                    at = (int)statement.Value!;
                    continue;
                case ScriptToken.Return or ScriptToken.EndOfScript or ScriptToken.JumpIfNot or ScriptToken.ComputedJump
                    or ScriptToken.PushExecutionFlow or ScriptToken.PopExecutionFlow or ScriptToken.PopExecutionFlowIfNot:
                    if (afterWait is not { } next)
                    {
                        return run.ToImmutable();
                    }

                    (at, afterWait) = (next, null);
                    break;
                default:
                    run.Add(statement);
                    afterWait = AfterWait(graph.Package, statement) ?? afterWait;
                    at = script[index + 1].Offset;
                    break;
            }
        }

        throw new InvalidDataException($"{graph.Path}: the statements from {call.Entry} do not end");
    }

    // Where the graph goes on after the wait a statement starts: Delay(this, seconds, (where, …)).
    private int? AfterWait(CookedPackage package, ScriptExpression statement)
    {
        return statement is { Token: ScriptToken.CallMath, Value: ScriptReference function, Operands: [_, _, { Token: ScriptToken.StructConstant, Operands: [{ Token: ScriptToken.SkipOffsetConstant, Value: int next }, ..] }] }
            && package.IsImportReference(function.Value) && packages.ScriptPath(package.Header.Imports[-function.Value - 1]) == DoorUnlockEvent.Delay
            ? next
            : null;
    }
}
