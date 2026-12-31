using System.Numerics;
using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

// The ARCs' bullets as this client sees them, whether it has the ARC or not: each bullet whose muzzle lies within the
// ARC's bullet effect range of the client is spawned on the client's own bullet proxy, which flies its tracer, and each
// world impact within the impact effect range plays its effect when the bullet arrives. Both are unreliable: a lost
// bullet or impact is not sent again.
internal sealed partial class PlayerArcs
{
    // Clients closer than this to where a bullet hits a player see it on the player, in centimetres.
    private const double PlayerHitRange = 2500;

    // The client looks for the bone next to the impact itself; the call only has to name one.
    private static readonly NetworkName s_struckBone = new("spine_02", 0);

    // The bunches naming the meshes of the characters bullets hit, by the player and the opening of the character's channel.
    private Dictionary<(long Player, int Opening), (ulong Mesh, ReliableKey Key)> _meshKeys = [];

    // Position in each ARC's fire log up to which this client has its bullets, by ARC index; none before its first service.
    private List<long>? _shotCursors;

    // The bunches naming the controller's bullet proxy and the projectile classes; none before the first bullet near the client.
    private IReadOnlyList<ReliableKey>? _proxyKeys;

    private void CopyShots(PlayerArcs copy)
    {
        copy._meshKeys = new Dictionary<(long Player, int Opening), (ulong Mesh, ReliableKey Key)>(_meshKeys);
        copy._shotCursors = _shotCursors is null ? null : [.. _shotCursors];
    }

    // The bullets and impacts the ARCs fired since the last service. ARCs there at the client's first service start after
    // what they fired before; an ARC spawned later from its first message.
    private void ServiceShots(IPlayerChannelsContext player, ReliableSender sender)
    {
        WorldArcs arcs = player.Raid.Arcs;
        IReadOnlyList<WorldArc> all = arcs.All;
        bool started = _shotCursors is not null;
        _shotCursors ??= [];
        while (_shotCursors.Count < all.Count)
        {
            _shotCursors.Add(started ? 0 : arcs.FireLog(all[_shotCursors.Count]).End);
        }

        for (int index = 0; index < all.Count; index++)
        {
            WorldArc arc = all[index];
            ArcFireLog log = arcs.FireLog(arc);
            if (_shotCursors[index] >= log.End)
            {
                continue;
            }

            (double bulletRange, double impactRange) = arcs.ShotAudience(arc);
            // The proxy is named while an ARC near enough to shoot at the client gets ready, ahead of its bullets.
            bool near = ArcRoutes.Distance(arcs.Pose(arc).Location, player.RelevancePosition) <= bulletRange;
            foreach (ArcFireMessage message in log.Since(_shotCursors[index]))
            {
                switch (message)
                {
                    case ArcShotMessage shot:
                        Shoot(player, sender, arc, shot, bulletRange);
                        continue;
                    case ArcImpactMessage impact:
                        Hit(player, sender, impact.Impact, impact.ProjectileClass, impactRange);
                        continue;
                    case ArcPlayerHitMessage struck:
                        HitPlayer(player, sender, struck, impactRange);
                        continue;
                }

                if (near)
                {
                    _ = ProxyNamed(player, sender);
                }
            }

            _shotCursors[index] = log.End;
        }
    }

    // One bullet's effect, when its muzzle is near enough. It names the ARC as the shooter only when the client has the ARC,
    // and no shooter otherwise.
    private void Shoot(IPlayerChannelsContext player, ReliableSender sender, WorldArc arc, ArcShotMessage shot, double range)
    {
        if (ArcRoutes.Distance(shot.Start, player.RelevancePosition) > range || !ProxyNamed(player, sender))
        {
            return;
        }

        NetObjectReference firedBy = Has(arc.Index) ? new NetObjectReference(arc.Guid) : NetObjectReference.None;
        Vector3 start = new((float)shot.Start.X, (float)shot.Start.Y, (float)shot.Start.Z);
        BulletSpawnEffect effect = new(Projectile(player, shot.ProjectileClass), start, shot.Velocity, shot.Range, shot.GravityScale,
            ArcWeaponDefaults.BulletTraceChannel, firedBy);
        sender.QueueUnreliable(Bunches.Actor(ChannelLayout.Controller, new StableSubobjectContent(player.Player.BulletProxy, effect.ToBlock()).Write), UnreliableContent.BulletEffect);
    }

    // One bullet that flew into a player: a client near them that has their character shows its effect on them, one further off
    // only that of an impact.
    private void HitPlayer(IPlayerChannelsContext player, ReliableSender sender, ArcPlayerHitMessage message, double range)
    {
        ArcBulletImpact impact = message.Impact;
        if (ArcRoutes.Distance(impact.Point, player.RelevancePosition) >= PlayerHitRange)
        {
            Hit(player, sender, impact, message.ProjectileClass, range);
            return;
        }

        if (!ProxyNamed(player, sender) || player.Raid.PlayerOf(message.Target) is not { } struck || player.Raid.State.FindPlayer(struck.Id) is not { } actors
            || MeshNamed(player, sender, struck.Id, actors) is not { } mesh)
        {
            return;
        }

        HitResult hit = new()
        {
            BlockingHit = true,
            Time = 1,
            Location = impact.Point,
            ImpactPoint = impact.Point,
            Normal = Double3.From(impact.Normal).ToVector3D(),
            ImpactNormal = Double3.From(impact.Normal).ToVector3D(),
            TraceStart = message.Muzzle,
            TraceEnd = impact.Point,
            HitObject = ActorInstanceHandle.Of(actors.Pawn),
            Component = new NetObjectReference(mesh),
            BoneName = s_struckBone,
        };
        BulletExpensiveHitEffect effect = new(hit, true, Projectile(player, message.ProjectileClass), false, false);
        sender.QueueUnreliable(Bunches.Actor(ChannelLayout.Controller, new StableSubobjectContent(player.Player.BulletProxy, effect.ToBlock()).Write), UnreliableContent.BulletEffect);
    }

    // The mesh of a character once the client has its name, which goes the first time; none while the client lacks the character.
    private ulong? MeshNamed(IPlayerChannelsContext player, ReliableSender sender, long id, WorldPlayer actors)
    {
        if ((id == player.Member.Id ? 0 : player.CharacterOpening(id)) is not { } opening)
        {
            return null;
        }

        if (_meshKeys.TryGetValue((id, opening), out (ulong Mesh, ReliableKey Key) named))
        {
            return sender.Pending(named.Key) ? null : named.Mesh;
        }

        (ObjectExports exports, ulong mesh) = player.Raid.State.MeshExports(actors);
        _meshKeys.Add((id, opening), (mesh, sender.Queue(Bunches.Exports(exports, [mesh]))));
        return null;
    }

    // One bullet's impact on the world, when the client is near enough to it.
    private void Hit(IPlayerChannelsContext player, ReliableSender sender, ArcBulletImpact impact, string projectileClass, double range)
    {
        if (ArcRoutes.Distance(impact.Point, player.RelevancePosition) > range || !ProxyNamed(player, sender))
        {
            return;
        }

        BulletHitData data = new(Projectile(player, projectileClass), impact.Point, QuantizedDirection.Compress(impact.Normal),
            QuantizedDirection.Compress(impact.Direction), NetObjectReference.None, true, false);
        sender.QueueUnreliable(Bunches.Actor(ChannelLayout.Controller, new StableSubobjectContent(player.Player.BulletProxy, new BulletHitEffect(data).ToBlock()).Write),
            UnreliableContent.BulletEffect);
    }

    /// <summary>
    /// How the client can name what dealt a hit: the ARC while the client has it, the projectile's class default object once
    /// the client has the projectile names (queued the first time); none otherwise.
    /// </summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="source">Where the hit came from.</param>
    /// <returns>The instigator and the causer.</returns>
    public (NetObjectReference Instigator, NetObjectReference Causer) HitNames(IPlayerChannelsContext player, ReliableSender sender, PlayerHitSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        NetObjectReference instigator = source.Arc is { } arc && Has(arc) ? new NetObjectReference(source.Instigator) : NetObjectReference.None;
        NetObjectReference causer = source.ProjectileClass is { } projectile && ProxyNamed(player, sender)
            ? new NetObjectReference(player.Raid.ArcProjectiles.Default(projectile))
            : NetObjectReference.None;
        return (instigator, causer);
    }

    // Whether the client has the controller's bullet proxy, the projectile classes and their default objects named; the
    // first time, the names are queued, each in a bunch of its own: together they are more than a packet holds on some maps.
    private bool ProxyNamed(IPlayerChannelsContext player, ReliableSender sender)
    {
        if (_proxyKeys is { } keys)
        {
            return !keys.Any(sender.Pending);
        }

        WorldPlayer named = player.Player;
        ProjectileClasses projectiles = player.Raid.ArcProjectiles;
        ObjectExports exports = new([.. player.Raid.State.BulletProxyExports(named).Records.Values, .. projectiles.Exports.Records.Values]);
        ulong[] roots = [named.BulletProxy, .. projectiles.Classes, .. projectiles.Defaults];
        _proxyKeys = [.. roots.Select(root => sender.Queue(Bunches.Exports(exports, [root])))];
        // Their own mesh too, so that the first bullet that hits them shows.
        _ = MeshNamed(player, sender, player.Member.Id, named);
        return false;
    }

    private static NetObjectReference Projectile(IPlayerChannelsContext player, string projectileClass) => new(player.Raid.ArcProjectiles.Class(projectileClass));
}
