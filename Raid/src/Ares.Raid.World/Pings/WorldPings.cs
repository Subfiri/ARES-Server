using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Pings;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Pings;

/// <summary>
/// The pings of a raid. A client asks for each; the raid decides where it is, what it shows and what it follows, and every
/// client of the squad is given it, its maker's too. A player has one ping and one marker on the map: a new one takes the
/// place of the last. A ping goes when its time is up, when its maker takes it off or leaves, or when what it is on is
/// gone. Used on the game loop only.
/// </summary>
public sealed class WorldPings
{
    /// <summary>Requests a player may make at once.</summary>
    public const int MostAtOnce = 5;

    // Requests a player may make per second over time: the client itself makes at most three.
    private const double PerSecond = 3;

    // How often the pings are looked at, as in the game.
    private const double CheckSeconds = 0.5;

    // The maker's client says when the time on a target is up; the raid does so itself when that does not come.
    private const double DetachLeeway = 1;

    // How long a ping holds on to a character.
    private const double CharacterSeconds = 5;

    private static readonly Vector3D s_up = new(0, 0, 1);

    private readonly RaidWorld _raid;
    private readonly PingTargets _targets;
    private readonly GameDataSet _data;
    private readonly HashSet<GameText> _texts;
    private readonly HashSet<string> _icons;
    private readonly List<RaidPing> _active = [];
    private readonly Dictionary<long, (double Left, double At)> _allowances = [];
    private int _lastId;
    private double _checkedAt;

    internal WorldPings(RaidWorld raid)
    {
        _raid = raid;
        _targets = new PingTargets(raid);
        _data = raid.GameData.Data;

        // A client may name its ping itself, as it does for the items it carries. The squad's clients load what it names, so
        // only what the game has pings for is passed on.
        _texts = [.. _data.PingInfos.Values.Select(info => info.Title).Concat(_data.ItemPingInfos.Values.Select(info => info.Name)).OfType<GameText>()];
        _icons = new HashSet<string>(_data.PingInfos.Values.Select(info => info.Icon).Concat(_data.ItemPingInfos.Values.Select(info => info.Icon)).OfType<string>(), StringComparer.Ordinal);
    }

    /// <summary>The pings in the raid, oldest first.</summary>
    public IReadOnlyList<RaidPing> Active => _active;

    /// <summary>Takes a player's request.</summary>
    /// <param name="asker">The player's channels.</param>
    /// <param name="request">What their client asks for.</param>
    /// <param name="view">What it looks at.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Why nothing came of it, in a word, or null.</returns>
    internal string? Take(IPlayerChannelsContext asker, PingRequest request, CameraView? view, double now)
    {
        // Letting go of a ping or taking it off counts for nothing: each works once.
        RaidPlayer player = asker.Member;
        switch (request)
        {
            case DetachPingRequest detach when Own(player, detach.PingId) is { } held:
                Detach(held);
                return null;
            case PingReplyRequest { Intent: PingIntent.Removed } removal when Own(player, removal.PingId) is { } unwanted:
                unwanted.End(new PingAnswer(++_lastId, player.Id, PingIntent.Removed, removal.Broadcast));
                _active.Remove(unwanted);
                return null;
        }

        if (player.Vitals.IsDead)
        {
            return "dead";
        }

        if (!Allowed(player.Id, now))
        {
            return "too-many";
        }

        switch (request)
        {
            case NewPingRequest { Intent: var made } when !Makes(made):
            case GroundPingRequest { Intent: var marked } when !Makes(marked):
                return "not-a-ping";
            case NewPingRequest ping:
                return Make(player, ping.Broadcast, Look(asker, ping with { Normal = Unit(ping.Normal) }, view), now);
            case GroundPingRequest ground:
                return Make(player, ground.Broadcast, _targets.Ground(ground.Location) is { } place ? OnMap(ground.Intent, place, s_up, ground.DialogueTag) : null, now);
            case PingReplyRequest reply:
                return Reply(player, reply);
            default:
                return "no-such-ping";
        }
    }

    /// <summary>Takes away the pings whose time is up, whose maker left, or whose target is gone.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    internal void Advance(double now)
    {
        if (!double.IsFinite(now) || _active.Count == 0 || now - _checkedAt < CheckSeconds)
        {
            return;
        }

        _checkedAt = now;
        foreach (RaidPing ping in _active)
        {
            if (now - ping.MadeAt >= PingIntents.Timeout(ping.Look.Intent) || _raid.Player(ping.Owner) is not { Left: false, Departed: false }
                || (ping.Look.Follows is { } target && !ping.Detached && _targets.Gone(target, ping.Look.Part)))
            {
                ping.End();
            }
            else if (!ping.Detached && now - ping.MadeAt >= ping.Look.AttachedLimit + DetachLeeway)
            {
                Detach(ping);
            }
            else
            {
                Follow(ping);
            }
        }

        _active.RemoveAll(ping => ping.Ended);
    }

    private RaidPing? Own(RaidPlayer player, int id) => _active.Find(ping => ping.Id == id && ping.Owner == player.Id);

    // The way a surface faces, or up when a client says nothing of use.
    private static Vector3D Unit(Vector3D normal)
    {
        double length = Double3.From(normal).Length();
        return length is > 0.5 and < 2 ? new Vector3D(normal.X / length, normal.Y / length, normal.Z / length) : s_up;
    }

    // Replies and a removal are no pings of their own.
    private static bool Makes(PingIntent intent) => !PingIntents.IsReply(intent) && intent != PingIntent.Removed;

    /// <summary>Computes a player's refilled ping allowance, sanitizing non-finite clock or balance inputs.</summary>
    /// <param name="left">Previous remaining allowance.</param>
    /// <param name="at">Clock timestamp when <paramref name="left"/> was recorded.</param>
    /// <param name="now">Current clock timestamp.</param>
    /// <param name="maxAtOnce">Maximum burst allowance.</param>
    /// <param name="perSecond">Allowance refill rate per second.</param>
    /// <returns>The clamped allowance in <c>[0, maxAtOnce]</c>.</returns>
    internal static double RefillAllowance(double left, double at, double now, double maxAtOnce, double perSecond)
    {
        if (!double.IsFinite(left))
        {
            left = maxAtOnce;
        }

        double elapsed = double.IsFinite(now) && double.IsFinite(at) ? Math.Max(0, now - at) : 0;
        return Math.Clamp(left + (elapsed * perSecond), 0, maxAtOnce);
    }

    // A player's allowance of requests, which fills up again over time.
    private bool Allowed(long player, double now)
    {
        if (!double.IsFinite(now))
        {
            return false;
        }

        (double left, double at) = _allowances.GetValueOrDefault(player, (MostAtOnce, now));
        left = RefillAllowance(left, at, now, MostAtOnce, PerSecond);
        bool allowed = left >= 1;
        _allowances[player] = (allowed ? left - 1 : left, now);
        return allowed;
    }

    private string? Make(RaidPlayer player, PingBroadcast broadcast, PingLook? look, double now)
    {
        if (look is null)
        {
            return "nowhere";
        }

        RaidPing ping = new(++_lastId, player.Id, broadcast, look, now);
        foreach (RaidPing last in _active.Where(last => last.Owner == player.Id && last.IsPin == ping.IsPin))
        {
            last.End();
        }

        _active.RemoveAll(last => last.Ended);
        Follow(ping);
        _active.Add(ping);
        _raid.Pinged(player, ping);
        return null;
    }

    private string? Reply(RaidPlayer player, PingReplyRequest reply)
    {
        if (_active.Find(ping => ping.Id == reply.PingId) is not { } answered || !_raid.AreFriends(answered.Owner, player.Id))
        {
            return "no-such-ping";
        }

        if (answered.Owner == player.Id || !PingIntents.Allows(answered.Look.Intent, reply.Intent))
        {
            return "no-such-answer";
        }

        if (answered.Answered(player.Id, reply.Intent))
        {
            return null;
        }

        answered.Answer(new PingAnswer(++_lastId, player.Id, reply.Intent, reply.Broadcast));
        _raid.Pinged(player, answered);
        return null;
    }

    private void Detach(RaidPing ping)
    {
        if (ping.Detached)
        {
            return;
        }

        Follow(ping);
        ping.Detached = true;
    }

    // Keeps a ping's place with its target, for clients that do not have the target.
    private void Follow(RaidPing ping)
    {
        if (ping is { Detached: false, Look.Follows: { } target })
        {
            ping.Position = _targets.Now(ping.Look, target) ?? ping.Position;
        }
    }

    // What a new ping shows, by what it is on; null when it is nowhere.
    private PingLook? Look(IPlayerChannelsContext asker, NewPingRequest request, CameraView? view)
    {
        PingTarget? target = _targets.Find(asker, request.Target);
        if (_targets.PlaceOf(request, target, view) is not { } place)
        {
            return null;
        }

        if (request.Intent == PingIntent.Pin)
        {
            return OnMap(PingIntent.Pin, place, s_up, request.DialogueTag);
        }

        if (request.Text is StringTableText text && _texts.Contains(new GameText(text.Table, text.Key)))
        {
            return new PingLook(request.Intent, place, request.Normal,
                new PingInformation(PingCategory.None, text, _icons.Contains(request.Icon) ? request.Icon : "", null, request.DialogueTag));
        }

        PingInfo? info = target?.Class is { } known ? _data.PingInfos.GetValueOrDefault(known) : null;
        return target switch
        {
            { Arc: not null } => OnArc(request, target, info, place),
            { Player: not null } => OnPlayer(asker.Member, request, target, info),
            { Pickup: { } pickup } => OnItem(request, target, pickup),
            _ when info is not null => new PingLook(request.Intent, info.AttachToRoot ? target!.Place : place, info.AttachToRoot ? s_up : request.Normal,
                Information(PingCategory.None, info, request.DialogueTag)),
            _ => OnMap(request.Intent, place, request.Normal, request.DialogueTag),
        };
    }

    // A ping on the ground or on what the game has no name for says where that is, which the clients find out themselves.
    private static PingLook OnMap(PingIntent intent, Vector3D place, Vector3D normal, NetGameplayTag? dialogue) => new(intent == PingIntent.Default ? PingIntent.Location : intent, place, normal,
        new PingInformation(PingCategory.Location, intent == PingIntent.Pin ? Text(GameNames.PingTexts.Waypoint) : null, "", null, dialogue));

    private PingLook OnArc(NewPingRequest request, PingTarget target, PingInfo? info, Vector3D place)
    {
        PingInformation information = Information(PingCategory.Enemy, info, request.DialogueTag);
        if (_raid.Arcs.IsWreck(target.Arc!) || (target.Part is { } broken && _raid.Arcs.Health(target.Arc!)?.IsBroken(broken) == true))
        {
            return new PingLook(request.Intent, place, request.Normal, information with
            {
                Category = PingCategory.None,
                Description = information.Description is { } name ? new OrderedFormatText(Text(GameNames.PingTexts.ScavengeableArc), [name]) : null,
                ObjectTag = Tag(GameNames.PingTags.Scavenge),
                DialogueTag = Tag(GameNames.PingTags.Scavengeable),
            })
            {
                Arc = target.Arc,
                OnWreck = true,
            };
        }

        // The small ones are pinged as a whole, the giants where the player points.
        bool whole = info is { AttachToRoot: true } or { ResetPositionOnTick: true };
        int frame = _raid.Arcs.Health(target.Arc!)?.Model.FramePartId ?? 0;
        return new PingLook(request.Intent, whole ? target.Place : place, whole ? s_up : request.Normal, information)
        {
            Arc = target.Arc,
            Follows = info is { SkipAttachment: true } ? null : target,
            Part = whole ? checked((ushort)frame) : target.Part ?? checked((ushort)frame),
            RequiresSight = true,
            VerticalOffset = info?.VerticalOffset ?? 0,
            FollowsPlace = info?.ResetPositionOnTick ?? false,
        };
    }

    private PingLook? OnPlayer(RaidPlayer player, NewPingRequest request, PingTarget target, PingInfo? info)
    {
        long pinged = target.Player!.Value;
        bool stranger = !_raid.AreFriends(pinged, player.Id);
        PlayerStateStatus status = _raid.Player(pinged)?.Vitals.Status ?? PlayerStateStatus.Dead;
        bool dead = status == PlayerStateStatus.Dead;
        if (dead && _data.PingInfos.GetValueOrDefault(GameNames.DeadRaiderClass) is { } deadInfo)
        {
            info = deadInfo;
        }

        List<string> tags = [stranger ? GameNames.PingTags.EnemyRaider : GameNames.PingTags.Squadmate];
        switch (status)
        {
            case PlayerStateStatus.Dbno:
                tags.Add(GameNames.PingTags.Downed);
                break;
            case PlayerStateStatus.Dead:
                tags.Add(GameNames.PingTags.Dead);
                break;
        }

        return _targets.PlaceOn(pinged) is not { } place ? null
            : new PingLook(request.Intent, place, request.Normal, Information(dead ? PingCategory.None : PingCategory.Player, info, request.DialogueTag))
            {
                Follows = target,
                RequiresSight = stranger && !dead,
                AttachedLimit = CharacterSeconds,
                OnStranger = stranger,
                Tags = tags,
            };
    }

    private PingLook OnItem(NewPingRequest request, PingTarget target, int pickup)
    {
        ItemPingInfo? item = _raid.GameData.Items.AssetId(_raid.Pickups.All[pickup].Item) is { } asset ? _data.ItemPingInfos.GetValueOrDefault(asset) : null;
        return new PingLook(request.Intent == PingIntent.Default ? PingIntent.Item : request.Intent, target.Place, s_up,
            new PingInformation(PingCategory.None, item?.Name is { } name ? Text(name) : null, item?.Icon ?? "", Tag(item?.ObjectTag), request.DialogueTag))
        {
            Follows = target,
        };
    }

    private PingInformation Information(PingCategory category, PingInfo? info, NetGameplayTag? dialogue) =>
        new(category, info?.Title is { } title ? Text(title) : null, info?.Icon ?? "", Tag(info?.ObjectTag), Tag(info?.DialogueTag) ?? dialogue);

    private NetGameplayTag? Tag(string? name) => name is null ? null : _data.GameplayTags.Find(name);

    private static StringTableText Text(GameText text) => new(text.Table, text.Key);
}
