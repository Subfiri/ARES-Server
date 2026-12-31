using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>A mine from buried loot as clients see it.</summary>
/// <param name="State">What it does: its light and its sound follow from it.</param>
/// <param name="DisarmedSince">Raid world time of the press that somebody disarms it with now, or null.</param>
internal readonly record struct BuriedMineView(StepOnMineState State, double? DisarmedSince);

/// <summary>What clients are sent about the mines that come up with buried loot (<see cref="BuriedMines"/>).</summary>
internal sealed class BuriedMineBunches : ISpawnedActors<BuriedMineView>
{
    // Static ids of the class, after those of the ARCs' arrivals, and dynamic ids of the mines, before those of the patches of fire.
    private const ulong FirstExportGuid = 0x3DB801;
    private const ulong FirstGuid = 0x3B000000;
    private const ulong GuidStride = 8;
    private const ulong InteractionOffset = 2;

    private readonly ReplicationContext _replication;
    private readonly BuriedMines _mines;
    private readonly ObjectExports _exports;
    private readonly ulong _archetype;

    /// <summary>The mines of a raid.</summary>
    /// <param name="replication">Replication context (knows the mine-state and interaction enums).</param>
    /// <param name="mines">The mines.</param>
    public BuriedMineBunches(ReplicationContext replication, BuriedMines mines)
    {
        _replication = replication;
        _mines = mines;
        NamedExports exports = new(FirstExportGuid);
        _archetype = mines.Mine is { } mine ? exports.AddClassDefault(mine.Class) : 0;
        _exports = exports.Build();
    }

    /// <summary>The interaction that disarms a mine.</summary>
    /// <param name="mine">The mine's index.</param>
    /// <returns>Its network id.</returns>
    public static ulong DisarmInteraction(int mine) => Guid(mine) + InteractionOffset;

    /// <summary>The mine an id belongs to.</summary>
    /// <param name="guid">Network id.</param>
    /// <param name="interaction">Whether it is that of the interaction that disarms it, instead of the mine's own.</param>
    /// <returns>The mine's index, or null.</returns>
    public int? IndexOf(ulong guid, bool interaction)
    {
        ulong first = FirstGuid + (interaction ? InteractionOffset : 0);
        return guid >= first && (guid - first) % GuidStride == 0 && (guid - first) / GuidStride < (ulong)_mines.All.Count ? (int)((guid - first) / GuidStride) : null;
    }

    /// <summary>Where the prompt that disarms a mine is.</summary>
    /// <param name="mine">The mine.</param>
    /// <returns>The place.</returns>
    public Vector3D Prompt(BuriedMine mine)
    {
        Vector3D offset = mine.Rotation.Rotate(_mines.Mine!.DisarmPlace.Location);
        return new Vector3D(mine.Location.X + offset.X, mine.Location.Y + offset.Y, mine.Location.Z + offset.Z);
    }

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches() => [Bunches.Exports(_exports, [_archetype])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int actor, int channel, int sequence, BuriedMineView state)
    {
        BuriedMine mine = _mines.All[actor];
        return new SpawnedWorldActor(channel, Guid(actor), _archetype, [],
        [
            _replication.Encode(ClassPaths.StepOnMine, new Dictionary<string, object?>
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
                [PropertyNames.MineState] = (ulong)state.State,
            }),
        ])
        {
            Location = mine.Location,
            Rotation = mine.Rotation,
        }.Open(sequence);
    }

    /// <inheritdoc />
    public ChannelBunch ComponentExportBunch(int actor) =>
        Bunches.Exports(new ObjectExports([new DynamicActorExport(Guid(actor)), new StableSubobjectExport(DisarmInteraction(actor), Guid(actor), StepOnMineClasses.DisarmInteraction, 0)]),
            [DisarmInteraction(actor)]);

    /// <inheritdoc />
    public ChannelBunch ComponentBunch(int actor, int channel, BuriedMineView state) => Bunches.Actor(channel, Interaction(actor, state).Write);

    /// <inheritdoc />
    /// <remarks>The client shows the blast when it is told of it apart from the state.</remarks>
    public ChannelBunch UpdateBunch(int actor, int channel, BuriedMineView shown, BuriedMineView state)
    {
        ActorContentBlock mine = _replication.Encode(ClassPaths.StepOnMine, new Dictionary<string, object?> { [PropertyNames.MineState] = (ulong)state.State });
        ActorContentBlock? blast = state.State == StepOnMineState.Detonated
            ? _replication.Calls().Call(ClassPaths.StepOnMine, FunctionNames.MulticastDetonate, new Dictionary<string, object?>(), RpcDirection.Multicast)
            : null;
        return Bunches.Actor(channel, writer =>
        {
            mine.Write(writer);
            Interaction(actor, state).Write(writer);
            blast?.Write(writer);
        });
    }

    private static ulong Guid(int mine) => FirstGuid + (GuidStride * (ulong)mine);

    private StableSubobjectContent Interaction(int mine, BuriedMineView state)
    {
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.CurrentInteractionState] = (ulong)(state.State is not (StepOnMineState.Armed or StepOnMineState.Triggered) ? CurrentInteractionState.Disabled
                : state.DisarmedSince is null ? CurrentInteractionState.Idle
                : CurrentInteractionState.Ongoing),
        };
        if (state.DisarmedSince is { } pressedAt)
        {
            values[PropertyNames.InteractionServerHoldStartedTime] = _mines.Mine!.Disarm.HoldStartsAt(pressedAt);
        }

        return new StableSubobjectContent(DisarmInteraction(mine), _replication.Encode(ClassPaths.StandardInteractionComponent, values));
    }
}
