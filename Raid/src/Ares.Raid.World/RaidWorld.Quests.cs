using System.Collections.Immutable;
using System.Globalization;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Pings;
using Ares.Raid.World.Players;
using Ares.Raid.World.Quests;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>What happens in the raid, as it counts for the players' quests.</content>
public sealed partial class RaidWorld
{
    // How often the raid looks where the players are and what they own: a walk through a place takes longer.
    private const double QuestInterval = 0.25;

    // How far beside and above the round body of an ARC a raider can stand on it, in centimetres: its plates and arms reach further. A guess.
    private const double MountRoom = 80;

    // How high above its interaction an item starts that the use of a quest object gives, in centimetres.
    private const double QuestItemHeight = 10;

    // The quest objects somebody used, by their interactions.
    private readonly HashSet<ulong> _usedQuestObjects = [];

    // The version of each player's inventory when their items were last counted.
    private readonly Dictionary<long, uint> _countedInventories = [];

    private double _questsAt = double.NegativeInfinity;

    /// <summary>Counts for the players' quests. Used on the game loop only.</summary>
    public RaidQuests Quests { get; }

    /// <summary>The players on more goals than their client can be told of, and how many it is not told of, for the log.</summary>
    public EventLog<(long Player, int Goals)> QuestGoalsLeftOut { get; } = [];

    /// <summary>The photos players took, each with what it showed of the targets their quests ask for, for the log.</summary>
    public EventLog<string> Photos { get; } = [];

    /// <summary>A player completed an interaction with an object, which may give experience, count for quests and unlock a text of the Codex.</summary>
    /// <param name="by">The player.</param>
    /// <param name="target">The object's interaction component.</param>
    /// <param name="interactions">Asset names of the interactions it counts as, whatever the object.</param>
    /// <param name="first">Whether nobody had interacted with the object before.</param>
    internal void Interacted(RaidPlayer by, ulong target, IReadOnlyList<string> interactions, bool first)
    {
        Experience.Interacted(by, target, interactions, first);
        if (!Quests.Listens(RaidGoalKind.Use) && !by.Codex.Waits(CodexObjectiveTypes.Interact))
        {
            return;
        }

        // What the map says of the object itself, and where it is; else the player stands at it.
        QuestUse? placed = QuestObjects.Find(target) ?? CrashedArcCatalog?.FindQuestUse(target);
        HashSet<long> uses = [.. placed?.CountsAs ?? [], .. QuestObjects.Ids(interactions)];
        if (uses.Count == 0)
        {
            return;
        }

        NoteUse(by, uses);
        Quests.Used(by.Id, target, uses, PlaceOf(placed) ?? by.Motion?.Motion.Position ?? by.Spawn.Location, first);
    }

    /// <summary>
    /// A player searched a container. It counts as what its class counts a search as, and for quests as what the rest of its
    /// interactions do that everyone may use: a container that is broken open first may count as something else once it is open.
    /// </summary>
    /// <param name="by">The player.</param>
    /// <param name="container">The container's class.</param>
    /// <param name="interaction">Its interaction component.</param>
    /// <param name="first">Whether nobody had searched it before.</param>
    internal void Searched(RaidPlayer by, LootContainerClass container, ulong interaction, bool first)
    {
        IEnumerable<string> others = GameData.QuestTargets.Classes.TryGetValue(container.Container.Class, out ImmutableArray<QuestInteraction> uses)
            ? uses.Where(use => !use.Limited).SelectMany(use => use.Quests) : [];
        Interacted(by, interaction, [.. container.Interactions.Union(others, StringComparer.Ordinal)], first);
        by.Tally.Opened(interaction);
    }

    /// <summary>Whether a goal would count the use of an object that is for players on a quest only.</summary>
    /// <param name="goal">The goal.</param>
    /// <param name="use">The object and its interaction.</param>
    /// <returns>True when it would, now.</returns>
    internal bool CountsUse(GoalProgress goal, QuestUse use) =>
        use.CountsAs.Contains(goal.Goal.Target) && use.Interaction is { Interaction: not null, Location: { } prompt }
        && Quests.TakesUse(goal, use.Id, PlaceOf(use) ?? prompt, !_usedQuestObjects.Contains(use.Id));

    /// <summary>A player used an object that is for players on a quest only.</summary>
    /// <param name="by">The player.</param>
    /// <param name="use">The object and its interaction.</param>
    internal void UsedQuestObject(RaidPlayer by, QuestUse use)
    {
        Interacted(by, use.Id, [], _usedQuestObjects.Add(use.Id));
        if (use.Interaction is not { Item: { } given, Location: { } place } || GameData.Data.Items.ByTechnicalName.GetValueOrDefault(given.Item) is not { } item)
        {
            return;
        }

        ContainerItem stack = new(checked((ushort)item.UsableIndex), Guid.NewGuid(), given.Amount, 1) { Source = ItemSource.PickupEnvironment };
        Pickups.Spawn(by.Id, stack, new PickupRelease(place, QuestItemHeight, 0), WorldSeconds(Clock()));
    }

    /// <summary>A player's item healed a raider.</summary>
    /// <param name="by">The player.</param>
    /// <param name="healed">User id of the raider.</param>
    /// <param name="item">Technical name of the item.</param>
    private void Healed(RaidPlayer by, long healed, string item) => Quests.Healed(by.Id, healed, StandsForItem(item));

    /// <summary>A player pinged something, or answered a ping on it.</summary>
    /// <param name="by">The player.</param>
    /// <param name="ping">The ping.</param>
    internal void Pinged(RaidPlayer by, RaidPing ping)
    {
        Quests.Pinged(by.Id, ping.Position, ping.Look.Arc is { } arc ? (arc.Guid, StandsFor(arc.Class)) : null);
        NotePing(by, ping);
    }

    /// <summary>A player took a photo, which counts for the goals whose target it shows.</summary>
    /// <param name="by">The player.</param>
    /// <param name="photo">The photo.</param>
    /// <param name="view">Where the camera was and looked to; null when the client did not say.</param>
    internal void Photographed(RaidPlayer by, TakenPhoto photo, CameraView? view)
    {
        if (view is not { } camera)
        {
            Photos.Add($"player {by.Id} took a photo without saying where the camera was");
            return;
        }

        List<string> judged = [];
        PhotoView taken = new(camera.From, camera.Aim, photo.FieldOfView);
        Quests.Photographed(by.Id, photo.Selfie, id => [.. Shown(id).Select(target => target.Location)]);
        Photos.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {by.Id} took a {(photo.Selfie ? "selfie" : "photo")} from ({taken.From.X:F0}, {taken.From.Y:F0}, {taken.From.Z:F0}), pitch {taken.Aim.Pitch:F1}, yaw {taken.Aim.Yaw:F1}, {taken.FieldOfView:F1} degrees wide: {(judged.Count == 0 ? "no open goal asks for one like it here" : string.Join(", ", judged))}"));
        return;

        IEnumerable<QuestPhotoTarget> Shown(long id)
        {
            foreach (QuestPhotoTarget target in GameData.PhotoTargets.Find(id))
            {
                PhotoVerdict verdict = PhotoTargets.Judge(target, taken, Collision);
                judged.Add($"{GameData.QuestTargets.ById[id].Name} {verdict}");
                if (verdict == PhotoVerdict.Shown)
                {
                    yield return target;
                }
            }
        }
    }

    // Where an object is, or at least its prompt.
    private static Vector3D? PlaceOf(QuestUse? use) => use?.Object.Location ?? use?.Interaction.Location;

    // Credits an ARC's damage, then tells the plugins.
    private void ArcDamaged(ArcDamageTaken damage)
    {
        CreditArcDamage(damage);
        Plugins.ArcDamaged(this, damage);
    }

    // Experience first, which knows whom it counts for.
    private void CreditArcDamage(ArcDamageTaken damage)
    {
        (long? dealt, long? destroyed) = Experience.ArcDamaged(damage, OwnerOf(damage.Instigator));
        if ((dealt ?? destroyed) is not { } player)
        {
            return;
        }

        NoteArcDamage(damage, player);
        NoteArcHit(damage, dealt, destroyed);
        QuestArc arc = new(damage.Arc.Guid, StandsFor(damage.Arc.Class), Arcs.Pose(damage.Arc).Location, StandsForItem(damage.Item));
        if (dealt is { } by)
        {
            Quests.Damaged(by, arc, damage.FrameDamage);
            Quests.DamagedAtOnce(by, arc, damage.FrameDamage, damage.At);
            if (Quests.Listens(RaidGoalKind.DamageRiding) && Mount(by) is { } mount)
            {
                Quests.DamagedRiding(by, arc, damage.FrameDamage, (mount.Guid, StandsFor(mount.Class)));
            }

            foreach (ArcDamagePart part in damage.Broken)
            {
                Quests.BrokeOff(by, arc, number => QuestTargets.IsPart(number, part.Tags));
            }
        }

        if (destroyed is not { } killer)
        {
            return;
        }

        Quests.Destroyed(killer, arc);
        Quests.DestroyedAtOnce(killer, arc, damage.At, damage.Thrown);
    }

    // The ARC a player stands on: their client says it is something that moves, and an ARC is right below them. The closest one counts.
    private WorldArc? Mount(long player)
    {
        if (Player(player)?.Motion is not { OnMovingObject: true, Motion: var motion })
        {
            return null;
        }

        return Arcs.Bodies.Select(body => (body.Index, Beside: double.Hypot(body.Centre.X - motion.Position.X, body.Centre.Y - motion.Position.Y),
                Above: motion.Position.Z - body.Centre.Z, body.Radius))
            .Where(body => body.Beside <= body.Radius + MountRoom && body.Above > 0 && body.Above <= (2 * body.Radius) + MountRoom)
            .OrderBy(body => body.Beside).Select(body => Arcs.All[body.Index]).FirstOrDefault();
    }

    // Something a player threw, or a missile of it, went off where it hit an ARC or a raider, unless it hit neither.
    private void CreditHit(RoundShooter owner, string thrown, ThrownHit? hit)
    {
        if (hit is null || !Quests.Listens(RaidGoalKind.Hit))
        {
            return;
        }

        Func<long, bool> item = StandsForItem(thrown);
        if (hit.Arc is { } index)
        {
            WorldArc arc = Arcs.All[index];
            Quests.Hit(owner.Id, new QuestArc(arc.Guid, StandsFor(arc.Class), Arcs.Pose(arc).Location, item));
        }
        else if (PlayerOf(hit.Target) is { } raider)
        {
            Quests.Hit(owner.Id, new QuestRaider(raider.Id, hit.Point, item));
        }
    }

    // Notes a player's damage for the end-of-round screen, and counts for quests what a raider did to another one and what an ARC or
    // lightning did to a raider: the health and the shield it took, as for the Codex.
    private void PlayerDamaged(PlayerDamageTaken damage)
    {
        NoteDamage(damage);
        double taken = damage.Outcome.HealthDealt + damage.Outcome.ShieldDamage;
        if (damage.Attacker is { } by && (Quests.Listens(RaidGoalKind.Damage) || Quests.Listens(RaidGoalKind.DamageAtOnce)))
        {
            QuestRaider raider = new(damage.Player.Id, damage.Shown.ImpactLocation, StandsForItem(damage.Shown.Item));
            Quests.DamagedRaider(by, raider, taken);
            Quests.DamagedAtOnce(by, raider, taken, Clock());
        }

        // Nobody deals lightning; a device that shocks has an owner.
        bool lightning = damage is { Attacker: null, Shown: { Instigator: 0, Arc: null } } && damage.Shown.DamageTag == GameData.Data.Names.ElectricDamageTag;
        if (Quests.Listens(RaidGoalKind.TakeDamage) && (lightning || damage.Shown.Arc is not null))
        {
            Quests.TookDamage(damage.Player.Id, damage.Player.Motion?.Motion.Position ?? damage.Shown.ImpactLocation, taken,
                damage.Shown.Arc is { } arc ? StandsFor(Arcs.All[arc].Class) : null);
        }
    }

    private Func<long, bool> StandsFor(ArcClass arc) => number => GameData.QuestTargets.IsArc(number, arc.Class.Class);

    private Func<long, bool> StandsForItem(string? technicalName)
    {
        ItemDefinition? item = technicalName is null ? null : GameData.Data.Items.ByTechnicalName.GetValueOrDefault(technicalName);
        return number => item is null ? number == QuestTargets.Anything : GameData.QuestTargets.IsItem(number, item);
    }

    // Counts what no event tells of: where the players are and what they carry. A player's quests count from their spawn until
    // their raid ends.
    private void AdvanceQuests(double now)
    {
        if (now - _questsAt < QuestInterval)
        {
            return;
        }

        _questsAt = now;
        foreach (RaidPlayer player in Players)
        {
            FollowQuests(player);
            FollowCodex(player);
            if (Quests.Listens(RaidGoalKind.Visit) && player is { Left: false, Departed: false, Vitals.IsDead: false, Motion: { } motion })
            {
                Quests.Visited(player.Id, motion.Motion.Position);
            }
        }
    }

    private void FollowQuests(RaidPlayer player)
    {
        if (player is not { SpawnedAt: not null, End: null, Quests.Goals.IsEmpty: false })
        {
            Quests.Leave(player.Id);
            return;
        }

        if (!Quests.Counts(player.Id))
        {
            Quests.Join(new QuestMember(player.Id, player.Party, player.Quests));
            int leftOut = WorldState.QuestGoalsLeftOut(player.Quests.Shown);
            if (leftOut > 0)
            {
                QuestGoalsLeftOut.Add((player.Id, leftOut));
            }
        }

        uint version = player.Inventory.Version;
        if (player.Quests.Items.IsEmpty || (_countedInventories.TryGetValue(player.Id, out uint counted) && counted == version))
        {
            return;
        }

        _countedInventories[player.Id] = version;
        Quests.Owns(player.Id, item => player.Owned(item));
    }
}
