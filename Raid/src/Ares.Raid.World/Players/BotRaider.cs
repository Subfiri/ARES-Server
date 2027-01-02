using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Players;

/// <summary>Snapshot of a bot raider's transform, velocity, and locomotion state.</summary>
/// <param name="Location">World position in centimetres.</param>
/// <param name="Rotation">World rotation in degrees.</param>
/// <param name="Velocity">Linear velocity in cm/s.</param>
/// <param name="Stance">Character stance.</param>
/// <param name="Locomotion">Current locomotion mode.</param>
public readonly record struct BotRaiderPose(
    Vector3D Location,
    Rotator Rotation = default,
    Vector3D Velocity = default,
    CharacterStance Stance = CharacterStance.Stand,
    LocoMode Locomotion = LocoMode.Still);

/// <summary>
/// A server-side bot raider tracked separately from real player connections so squad counts,
/// extraction logic, and <see cref="RaidWorld.Ended"/> are unaffected.
/// </summary>
public sealed class BotRaider
{
    private BotRaiderPose _pose;
    private PlayerEmote? _emote;
    private bool _despawned;

    internal BotRaider(long id, string name, BotRaiderPose pose, double spawnedAt, BotRaiderController? controller)
    {
        Id = id;
        Name = name;
        _pose = pose;
        SpawnedAt = spawnedAt;
        Controller = controller;
    }

    /// <summary>Synthetic identifier for this bot raider (negative by default to stay clear of real user ids).</summary>
    public long Id { get; }

    /// <summary>Display or diagnostic name for the bot raider.</summary>
    public string Name { get; }

    /// <summary>Raid clock reading when the bot was spawned, in seconds.</summary>
    public double SpawnedAt { get; }

    /// <summary>Optional controller that drives this bot raider on raid ticks.</summary>
    public BotRaiderController? Controller { get; }

    /// <summary>Current pose and locomotion state.</summary>
    public BotRaiderPose Pose => Volatile.Read(ref _poseBox).Value;

    // Boxed pose for atomic snapshot reads without locking.
    private PoseBox _poseBox = new(default);

    /// <summary>Current world position in centimetres.</summary>
    public Vector3D Location => Pose.Location;

    /// <summary>Current world rotation in degrees.</summary>
    public Rotator Rotation => Pose.Rotation;

    /// <summary>Current linear velocity in cm/s.</summary>
    public Vector3D Velocity => Pose.Velocity;

    /// <summary>Current character stance.</summary>
    public CharacterStance Stance => Pose.Stance;

    /// <summary>Current locomotion mode.</summary>
    public LocoMode Locomotion => Pose.Locomotion;

    /// <summary>Latest emote triggered on this bot raider, mirroring <see cref="RaidPlayer.Emote"/>.</summary>
    public PlayerEmote? Emote => Volatile.Read(ref _emote);

    /// <summary>Whether the bot raider has been despawned from the raid.</summary>
    public bool Despawned => Volatile.Read(ref _despawned);

    internal void SetPose(BotRaiderPose pose)
    {
        _pose = pose;
        Volatile.Write(ref _poseBox, new PoseBox(pose));
    }

    internal void SyncInitialPose() => Volatile.Write(ref _poseBox, new PoseBox(_pose));

    internal PlayerEmote PlayEmote(EmoteDefinition emote, EmoteQuickReplyState quickReply, double now, double worldSeconds)
    {
        ArgumentNullException.ThrowIfNull(emote);
        PlayerEmote? current = Emote;
        bool lasts = emote.HasDuration || emote.Synced;
        double? endsAt = lasts && emote is { Synced: false, Duration: > 0 } ? now + emote.Duration : null;
        PlayerEmote next = new((current?.Activation ?? 0) + 1, emote, !(current?.DirtyFlag ?? false), worldSeconds, quickReply, endsAt, lasts);
        Volatile.Write(ref _emote, next);
        return next;
    }

    internal bool EndEmote()
    {
        if (Emote is not { Active: true } running)
        {
            return false;
        }

        Volatile.Write(ref _emote, running with { Active = false });
        return true;
    }

    internal void AdvanceEmote(double now)
    {
        if (Emote is { Active: true, EndsAt: { } endsAt } running && now >= endsAt)
        {
            Volatile.Write(ref _emote, running with { Active = false });
        }
    }

    internal void MarkDespawned() => Volatile.Write(ref _despawned, true);

    private sealed class PoseBox(BotRaiderPose value)
    {
        public BotRaiderPose Value { get; } = value;
    }
}

/// <summary>
/// Optional lifecycle and tick controller for a <see cref="BotRaider"/>. All hooks run on the raid's game loop.
/// </summary>
public abstract class BotRaiderController
{
    /// <summary>Called once right after the bot raider is added to the raid.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="bot">The spawned bot raider.</param>
    public virtual void OnSpawned(RaidWorld raid, BotRaider bot)
    {
    }

    /// <summary>Called on each raid tick while the bot raider remains active.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="bot">The bot raider.</param>
    /// <param name="now">The raid's clock, in seconds.</param>
    public virtual void OnTick(RaidWorld raid, BotRaider bot, double now)
    {
    }

    /// <summary>Called once right after the bot raider is marked despawned.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="bot">The despawned bot raider.</param>
    public virtual void OnDespawned(RaidWorld raid, BotRaider bot)
    {
    }
}
