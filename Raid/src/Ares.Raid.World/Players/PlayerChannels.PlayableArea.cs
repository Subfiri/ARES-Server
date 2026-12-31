using Ares.Raid.Transport;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The character's registration to the raid's playable area on its own client: its component is named, then told the area
/// once. An area of the persistent level opens with the map's other static actors, before the character. One in a cell is
/// named and opened here, once the client has loaded the cell; maps keep it in a cell that never unloads.
/// </summary>
public sealed partial class PlayerChannels
{
    private PlayableAreaStep _playableAreaStep;
    private ReliableKey? _playableAreaKey;

    private enum PlayableAreaStep
    {
        Closed,
        AreaNamed,
        AreaOpened,
        ComponentNamed,
        Registered,
    }

    // Runs only for a possessed character: the client drops the registration of a character it does not control yet, and
    // a second one for the same area changes nothing.
    private void ServicePlayableArea(ReliableSender sender)
    {
        if (_playableAreaStep == PlayableAreaStep.Registered || (_playableAreaKey is { } sent && sender.Pending(sent)))
        {
            return;
        }

        string level = _raid.Imports.PlayableArea.Level;
        switch (_playableAreaStep)
        {
            case PlayableAreaStep.Closed when level == _raid.GameData.Map.MapPackage:
            case PlayableAreaStep.AreaOpened:
                _playableAreaKey = sender.Queue(Bunches.Exports(_raid.State.PlayableAreaExports(_player), [_player.PlayableAreaAgent]));
                _playableAreaStep = PlayableAreaStep.ComponentNamed;
                break;
            case PlayableAreaStep.Closed when _visibleLevels.Contains(level):
                _playableAreaKey = sender.Queue(Bunches.Exports(_raid.Imports.Exports, [_raid.PlayableArea.Guid], _placedLevelNames));
                _playableAreaStep = PlayableAreaStep.AreaNamed;
                break;
            case PlayableAreaStep.AreaNamed:
                _playableAreaKey = sender.Queue(_raid.PlayableArea.Open(sender.NextSequence(ChannelLayout.PlayableArea)));
                _playableAreaStep = PlayableAreaStep.AreaOpened;
                break;
            case PlayableAreaStep.ComponentNamed:
                sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.PlayableAreaRegistration(_player).Write));
                _playableAreaStep = PlayableAreaStep.Registered;
                break;
        }
    }
}
