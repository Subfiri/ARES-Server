using System.Numerics;
using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The rounds of the raid's launchers as one player sees them (<see cref="LaunchedRounds.Feed"/>): another player's round
/// fired near enough is spawned on the client's own bullet proxy, which flies its trail, and where a round hits near enough
/// its effect plays. The shooter's own client flies its round itself and only gets the effect where it hits. A projectile
/// class is named the first time the client needs it, and what needs it waits for that. Both calls are unreliable: a lost
/// one is not sent again.
/// </summary>
internal sealed class PlayerShots : IPlayerFamily
{
    // Clients whose character is within this distance of where a round starts see it, and of where it hits its effect, in
    // centimetres: the ranges of the ARCs' bullets.
    private const double RoundRange = 13000;
    private const double ImpactRange = 5000;

    // Seconds a round or its effect waits for its class to be named before it is dropped.
    private const double MostWaited = 1;

    private long? _cursor;
    private Dictionary<string, ReliableKey> _named = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerShots copy = (PlayerShots)MemberwiseClone();
        copy._named = new Dictionary<string, ReliableKey>(_named, StringComparer.Ordinal);
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        ArcFireLog feed = player.Raid.Rounds.Feed;
        long cursor = _cursor ?? feed.End;
        if (cursor < feed.End)
        {
            // The messages go out in order, up to the first that still waits for its projectile class.
            cursor = Math.Max(cursor, feed.Start) + feed.Since(cursor).TakeWhile(message => Send(player, sender, message) || now - message.Time >= MostWaited).Count();
        }

        _cursor = cursor;
    }

    // Sends one message when it concerns the client; false when it waits for its projectile class.
    private bool Send(IPlayerChannelsContext player, ReliableSender sender, ArcFireMessage message)
    {
        switch (message)
        {
            case PlayerShotMessage { Shot: { } shot } fired when fired.Shooter != player.Member.Id && ArcRoutes.Distance(shot.Start, player.RelevancePosition) <= RoundRange:
                if (Named(player, sender, shot.ProjectileClass) is not { } round)
                {
                    return false;
                }

                NetObjectReference firedBy = player.Mapped(fired.Pawn) ? new NetObjectReference(fired.Pawn) : NetObjectReference.None;
                Vector3 start = new((float)shot.Start.X, (float)shot.Start.Y, (float)shot.Start.Z);
                Call(player, sender, new BulletSpawnEffect(round, start, shot.Velocity, shot.Range, shot.GravityScale, ArcWeaponDefaults.BulletTraceChannel, firedBy).ToBlock());
                return true;
            case ArcImpactMessage { Impact: var impact } hit when ArcRoutes.Distance(impact.Point, player.RelevancePosition) <= ImpactRange:
                if (Named(player, sender, hit.ProjectileClass) is not { } projectile)
                {
                    return false;
                }

                Call(player, sender, new BulletHitEffect(new BulletHitData(projectile, impact.Point, QuantizedDirection.Compress(impact.Normal), QuantizedDirection.Compress(impact.Direction),
                    NetObjectReference.None, true, false)).ToBlock());
                return true;
            default:
                return true;
        }
    }

    private static void Call(IPlayerChannelsContext player, ReliableSender sender, ActorContentBlock block) =>
        sender.QueueUnreliable(Bunches.Actor(ChannelLayout.Controller, new StableSubobjectContent(player.Player.BulletProxy, block).Write), UnreliableContent.BulletEffect);

    // A projectile class once the client has it and its bullet proxy named; the first time, the names are queued.
    private NetObjectReference? Named(IPlayerChannelsContext player, ReliableSender sender, string projectileClass)
    {
        ProjectileClasses classes = player.Raid.FirearmProjectiles;
        ulong named = classes.Class(projectileClass);
        if (_named.TryGetValue(projectileClass, out ReliableKey key))
        {
            return sender.Pending(key) ? null : new NetObjectReference(named);
        }

        ObjectExports exports = new([.. player.Raid.State.BulletProxyExports(player.Player).Records.Values, .. classes.Exports.Records.Values]);
        _named[projectileClass] = sender.Queue(Bunches.Exports(exports, [player.Player.BulletProxy, named, classes.Default(projectileClass)]));
        return null;
    }
}
