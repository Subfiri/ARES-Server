using Ares.Common.GameData;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World;

public sealed partial class RaidWorld
{
    private readonly List<BotRaider> _botRaiders = [];
    private readonly Dictionary<long, BotRaider> _botRaidersById = [];
    private long _nextBotRaiderId = -1;

    /// <summary>
    /// Active bot raiders in the raid, tracked separately from <see cref="Players"/> so squad sizes,
    /// player counts, and <see cref="Ended"/> are unaffected.
    /// </summary>
    public IReadOnlyList<BotRaider> BotRaiders
    {
        get
        {
            lock (_lock)
            {
                return [.. _botRaiders];
            }
        }
    }

    /// <summary>Looks up an active bot raider by identifier.</summary>
    /// <param name="botId">The bot raider's identifier.</param>
    /// <returns>The bot raider, or null when not active in this raid.</returns>
    public BotRaider? BotRaider(long botId)
    {
        lock (_lock)
        {
            return _botRaidersById.GetValueOrDefault(botId);
        }
    }

    /// <summary>
    /// Spawns a bot raider in the raid without adding a real player connection or squad slot.
    /// </summary>
    /// <param name="name">Display or diagnostic name for the bot.</param>
    /// <param name="location">Initial world position in centimetres.</param>
    /// <param name="rotation">Initial rotation in degrees.</param>
    /// <param name="controller">Optional controller invoked on spawn, tick, and despawn.</param>
    /// <param name="id">Optional explicit identifier; when null, the next negative synthetic id is assigned.</param>
    /// <returns>The spawned bot raider.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is blank or <paramref name="id"/> collides with a player or active bot.</exception>
    public BotRaider SpawnBotRaider(string name, Vector3D location, Rotator rotation = default, BotRaiderController? controller = null, long? id = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Bot raider name must not be blank.", nameof(name));
        }

        BotRaider bot;
        lock (_lock)
        {
            long botId = id ?? NextFreeBotRaiderId();
            if (botId == 0)
            {
                throw new ArgumentException("Bot raider id must not be 0.", nameof(id));
            }

            if (_playersById.ContainsKey(botId))
            {
                throw new ArgumentException($"Bot raider id {botId} collides with a player in this raid.", nameof(id));
            }

            if (_botRaidersById.ContainsKey(botId))
            {
                throw new ArgumentException($"Bot raider id {botId} is already active in this raid.", nameof(id));
            }

            bot = new BotRaider(botId, name, new BotRaiderPose(location, rotation), Clock(), controller);
            bot.SyncInitialPose();
            _botRaiders.Add(bot);
            _botRaidersById.Add(botId, bot);
        }

        controller?.OnSpawned(this, bot);
        return bot;
    }

    /// <summary>Despawns an active bot raider and invokes its controller's despawn hook.</summary>
    /// <param name="botId">The bot raider's identifier.</param>
    /// <returns>True when the bot was active and removed; otherwise false.</returns>
    public bool DespawnBotRaider(long botId)
    {
        BotRaider? bot;
        lock (_lock)
        {
            if (!_botRaidersById.Remove(botId, out bot))
            {
                return false;
            }

            _botRaiders.Remove(bot);
            bot.MarkDespawned();
        }

        bot.Controller?.OnDespawned(this, bot);
        return true;
    }

    /// <summary>Updates the pose and locomotion snapshot of an active bot raider.</summary>
    /// <param name="botId">The bot raider's identifier.</param>
    /// <param name="pose">The new pose.</param>
    /// <returns>True when the bot was active and updated; otherwise false.</returns>
    public bool SetBotRaiderPose(long botId, BotRaiderPose pose)
    {
        BotRaider? bot = BotRaider(botId);
        if (bot is null)
        {
            return false;
        }

        bot.SetPose(pose);
        return true;
    }

    /// <summary>
    /// Triggers an emote on an active bot raider, mirroring <see cref="PlayerEmotes"/> state transitions
    /// (incrementing activation count, flipping dirty flag, stamping raid world time, and scheduling auto-end).
    /// </summary>
    /// <param name="botId">The bot raider's identifier.</param>
    /// <param name="emote">The emote definition to play.</param>
    /// <param name="quickReply">Optional quick-reply audience for the emote voice line.</param>
    /// <param name="now">Optional raid clock reading; defaults to <see cref="Clock"/>.</param>
    /// <returns>The published <see cref="PlayerEmote"/> state, or null when the bot is not active.</returns>
    public PlayerEmote? TriggerBotRaiderEmote(long botId, EmoteDefinition emote, EmoteQuickReplyState quickReply = EmoteQuickReplyState.None, double? now = null)
    {
        ArgumentNullException.ThrowIfNull(emote);
        BotRaider? bot = BotRaider(botId);
        if (bot is null)
        {
            return null;
        }

        double at = now ?? Clock();
        return bot.PlayEmote(emote, quickReply, at, WorldSeconds(at));
    }

    /// <summary>Ends the currently active emote on a bot raider, if any.</summary>
    /// <param name="botId">The bot raider's identifier.</param>
    /// <returns>True when an active emote was ended; otherwise false.</returns>
    public bool EndBotRaiderEmote(long botId)
    {
        BotRaider? bot = BotRaider(botId);
        if (bot is null)
        {
            return false;
        }

        return bot.EndEmote();
    }

    // Advances active bot raider controllers and auto-expires timed emotes.
    private void AdvanceBotRaiders(double now)
    {
        BotRaider[] active;
        lock (_lock)
        {
            if (_botRaiders.Count == 0)
            {
                return;
            }

            active = [.. _botRaiders];
        }

        foreach (BotRaider bot in active)
        {
            if (bot.Despawned)
            {
                continue;
            }

            bot.AdvanceEmote(now);
            bot.Controller?.OnTick(this, bot, now);
        }
    }

    private long NextFreeBotRaiderId()
    {
        while (_botRaidersById.ContainsKey(_nextBotRaiderId) || _playersById.ContainsKey(_nextBotRaiderId))
        {
            _nextBotRaiderId--;
        }

        return _nextBotRaiderId--;
    }
}
