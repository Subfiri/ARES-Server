using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World.Onboarding;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The copies of levels a client loads only when the server tells it to. The character waits for them, or it would fall through the
/// world. The log says whether the client finds the objects in them under the server's names.
/// </summary>
public sealed partial class PlayerChannels
{
    // How long a client gets before the log says which levels are still missing.
    private const double LevelCopiesLateSeconds = 30;

    // A client that does not find the playable area says so at once; without word from it for this long, it found the area.
    private const double AreaFoundSeconds = 5;

    private double? _levelCopiesSentAt;
    private bool _levelCopiesLate;
    private bool _levelCopiesSeen;
    private bool _areaNotFound;
    private double? _areaOpenedAt;
    private bool _areaAnswered;

    // Whether the client shows every copy the map has for it: right away on maps without any.
    private bool LevelCopiesShown => _raid.GameData.Map.LevelCopies.All(copy => _visibleLevels.Contains(copy.Package));

    private void ServiceLevelCopies(ReliableSender sender, double now)
    {
        MapData map = _raid.GameData.Map;
        if (map.LevelCopies.IsEmpty || Phase < DeliveryPhase.InitialLevelsPending)
        {
            return;
        }

        if (_levelCopiesSentAt is not { } sentAt)
        {
            IPlayerChannelsContext context = this;
            foreach (LevelCopy copy in map.LevelCopies)
            {
                context.QueueControllerCall(sender, FunctionNames.LoadLevelInstanceBySoftObjectPtr, new Dictionary<string, object?>
                {
                    [PropertyNames.InLevel] = LevelCopyNames.Source(copy),
                    [PropertyNames.InLocation] = copy.Location,
                    [PropertyNames.Rotation] = default(Rotator),
                    [PropertyNames.InName] = copy.InstanceName,
                }, reliable: true);
                NoteLevelCopy($"told to load {LevelCopyNames.Source(copy)} as {copy.InstanceName}");
            }

            _levelCopiesSentAt = now;
            return;
        }

        if (!_levelCopiesSeen && LevelCopiesShown)
        {
            _levelCopiesSeen = true;
            NoteLevelCopy($"shows {string.Join(" and ", map.LevelCopies.Select(copy => _placedLevelNames[copy.Package]))}");
        }

        if (!_levelCopiesSeen && !_levelCopiesLate && now - sentAt >= LevelCopiesLateSeconds)
        {
            _levelCopiesLate = true;
            NoteLevelCopy($"still does not show {string.Join(" and ", map.LevelCopies.Where(copy => !_visibleLevels.Contains(copy.Package)).Select(LevelCopyNames.Package))}");
        }

        NoteAreaAnswer(now);
    }

    // The playable area is the first object of a copy the server names, so its channel tells whether the names are right.
    private void NoteAreaAnswer(double now)
    {
        if (_areaAnswered || _playableAreaStep < PlayableAreaStep.ComponentNamed || LevelCopyNames.CopyOf(_raid.GameData.Map, _raid.Imports.PlayableArea.Level) is not { } copy)
        {
            return;
        }

        _areaOpenedAt ??= now;
        if (!_areaNotFound && now - _areaOpenedAt < AreaFoundSeconds)
        {
            return;
        }

        _areaAnswered = true;
        string name = $"{_placedLevelNames[copy.Package]}.{LevelCopyNames.World(copy)}:{_raid.GameData.Map.World.PersistentLevelName}.{_raid.Imports.PlayableArea.Actor}";
        NoteLevelCopy(_areaNotFound ? $"does NOT find {name}: the names of the objects in the level copies are wrong" : $"finds {name}: the names of the objects in the level copies are right");
    }

    private void NoteLevelCopy(string what) => _raid.LevelCopyEvents.Add($"player {_member.Id}: {what}");
}
