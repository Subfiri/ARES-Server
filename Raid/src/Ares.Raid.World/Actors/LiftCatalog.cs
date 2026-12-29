using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The map's lifts as clients get them, by lift index. The map places them: a lift and its two buttons are named by their map
/// paths, and its channel opens with where it is and with the state of both buttons, which are parts of it.
/// </summary>
public sealed class LiftCatalog : IPlacedDevices<LiftView>
{
    private readonly ReplicationContext _replication;
    private readonly ImmutableArray<MovableLift> _lifts;
    private readonly ObjectExports _exports;
    private readonly ulong[] _actors;
    private readonly Dictionary<LiftButtonId, ulong> _buttons = [];
    private readonly Dictionary<ulong, LiftButtonId> _byInteraction;

    private LiftCatalog(ReplicationContext replication, MapPaths paths, ImmutableArray<MovableLift> lifts)
    {
        _replication = replication;
        _lifts = lifts;
        _actors = [.. lifts.Select(lift => paths.MapObject(paths.Level(lift.Cell), lift.Actor))];
        for (int lift = 0; lift < lifts.Length; lift++)
        {
            _buttons[new LiftButtonId(lift, false)] = paths.MapObject(_actors[lift], MovableLiftClasses.PlatformButton);
            _buttons[new LiftButtonId(lift, true)] = paths.MapObject(_actors[lift], MovableLiftClasses.BaseButton);
        }

        _byInteraction = _buttons.ToDictionary(button => button.Value, button => button.Key);
        _exports = paths.Exports();
    }

    /// <summary>The lifts of a map.</summary>
    /// <param name="replication">Replication context (knows the platforms' state enum).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <returns>The lifts, or null on a map without any.</returns>
    public static LiftCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return map.Lifts.IsEmpty ? null : new LiftCatalog(replication, paths, map.Lifts);
    }

    /// <summary>Level that places a lift.</summary>
    /// <param name="lift">Lift index.</param>
    /// <returns>The level.</returns>
    public string Cell(int lift) => _lifts[lift].Cell;

    /// <summary>Id of a button's interaction.</summary>
    /// <param name="button">The button.</param>
    /// <returns>The id.</returns>
    public ulong Interaction(LiftButtonId button) => _buttons[button];

    /// <summary>The button an interaction id belongs to.</summary>
    /// <param name="interaction">Interaction id.</param>
    /// <returns>The button, or null when it is none of a lift.</returns>
    public LiftButtonId? Find(ulong interaction) => _byInteraction.TryGetValue(interaction, out LiftButtonId button) ? button : null;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) =>
        [Bunches.Exports(_exports, [_buttons[new LiftButtonId(device, false)], _buttons[new LiftButtonId(device, true)]])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, LiftView state)
    {
        Dictionary<string, object?> values = state.Platform.Values();
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        return new StaticActorInitialization(new StaticActorReference(_actors[device]), [_replication.Encode(MovableLiftClasses.PlatformClass, values)])
        {
            Components = [ButtonContent(device, atBase: false, state.OnPlatform), ButtonContent(device, atBase: true, state.AtBase)],
        }.ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, LiftView previous, LiftView state) => Bunches.Actor(channel, writer =>
    {
        if (previous.Platform != state.Platform)
        {
            _replication.Encode(MovableLiftClasses.PlatformClass, state.Platform.Values()).Write(writer);
        }

        if (previous.OnPlatform != state.OnPlatform)
        {
            ButtonContent(device, atBase: false, state.OnPlatform).Write(writer);
        }

        if (previous.AtBase != state.AtBase)
        {
            ButtonContent(device, atBase: true, state.AtBase).Write(writer);
        }
    });

    private StaticSubobjectContent ButtonContent(int lift, bool atBase, CurrentInteractionState state) => new(
        _buttons[new LiftButtonId(lift, atBase)],
        _replication.Encode(ClassPaths.StandardInteractionComponent, new Dictionary<string, object?>
        {
            [PropertyNames.CurrentInteractionState] = (ulong)state,
        }));
}
