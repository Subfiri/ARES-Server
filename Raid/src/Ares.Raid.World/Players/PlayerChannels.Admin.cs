using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// Operator commands acting on this player: moving the character and spawning containers and ARCs next to it. A teleport is a
/// pawn frame at the client's latest input frame that puts the character at rest at the destination; the client
/// takes every pawn frame as its character's state, rolls its prediction back to that frame and continues from
/// there. Until the client's reports come from the destination, no other frame goes out, so none moves it back.
/// </summary>
public sealed partial class PlayerChannels
{
    // How far past its prompt's depth, on a container's front, a teleport to it puts the character, and the height
    // above the container's base it starts from (it then settles on the floor).
    private const double LootTeleportDistance = 90;
    private const double LootTeleportLift = 50;

    // How far in front of the character a spawned container stands.
    private const double SpawnedLootDistance = 200;

    // How far in front of the character a spawned ARC hovers, and its height above the character's feet: about head
    // height, the top of the character's capsule.
    private const double SpawnedArcDistance = 350;
    private static double SpawnedArcHeight => 2 * PlayerStartCapsule.Group.HalfHeight;

    // A large ARC goes this many of its body radii away, and half as many up, so that it touches neither the player nor the ground.
    // One on legs goes away as far as its feet reach at least, and a body radius more.
    private const double SpawnedArcBodies = 3;

    // Seconds a teleport waits for the client's reports to come from its destination; then frames resume anyway.
    private const double TeleportConfirmSeconds = 3;

    // A destination this close to the character, in centimetres, is where it already stands. Kept small: a report from before such a
    // move counts as one from after it.
    private const double SamePlace = 5;

    private PendingTeleport? _teleport;

    /// <summary>The player's user id.</summary>
    public long UserId => _member.Id;

    /// <summary>The player's in-game name from the party profiles, or null when the party sent none.</summary>
    public string? DisplayName => _member.Profiles.FirstOrDefault(profile => profile.TenancyUserId.Value == (ulong)_member.Id)?.DisplayName;

    /// <summary>Where the character stands (at its feet): a pending teleport's destination, else the latest reported position.</summary>
    public Vector3D? CharacterPosition => _teleport?.Position ?? InputPosition;

    /// <summary>The character's heading in radians: a pending teleport's, else the latest reported one.</summary>
    public double? CharacterYaw => _teleport?.Yaw ?? InputYaw;

    /// <summary>Whether a teleport waits for the client's reports to come from its destination.</summary>
    public bool TeleportPending => _teleport is not null;

    /// <summary>Teleport frames sent.</summary>
    public int Teleports { get; private set; }

    /// <summary>The raid's loot containers, including those spawned during the raid.</summary>
    public IReadOnlyList<LootContainer> LootContainers => _raid.Loot.Containers;

    /// <summary>Moves the character to a place, at rest.</summary>
    /// <param name="position">Destination at the character's feet, in world units.</param>
    /// <param name="yaw">Heading in radians, or null to keep the current one.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal Teleport(Vector3D position, double? yaw = null)
    {
        if (Phase != DeliveryPhase.Possessed)
        {
            return AdminRefusal.NotPossessed;
        }

        if (_departure.Departed)
        {
            return AdminRefusal.Departed;
        }

        if (_teleport is not null)
        {
            return AdminRefusal.TeleportPending;
        }

        if (_frames.InteractionFramesHeld(this, _raid.Clock()) || _families.Of<PlayerLoot>().ContainerOpen)
        {
            return AdminRefusal.Busy;
        }

        if (!(Math.Abs(position.X) < PawnBlackboard.PositionRange && Math.Abs(position.Y) < PawnBlackboard.PositionRange
            && Math.Abs(position.Z) < PawnBlackboard.PositionRange) || yaw is { } heading && !double.IsFinite(heading))
        {
            return AdminRefusal.OutOfRange;
        }

        Vector3D from = InputPosition ?? _member.Spawn.Location;
        _teleport = new PendingTeleport(position, yaw ?? InputYaw ?? (_member.Spawn.Yaw * Math.PI / 180), from);
        return AdminRefusal.None;
    }

    /// <summary>Moves the character in front of a container, facing its prompt.</summary>
    /// <param name="index">Index in <see cref="LootContainers"/>.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal TeleportToLoot(int index)
    {
        if (index < 0 || index >= _raid.Loot.Containers.Count)
        {
            return AdminRefusal.NoSuchContainer;
        }

        LootContainer container = _raid.Loot.Containers[index];
        // Stand on the container's front (its +X; the prompt is often on a side), past the prompt's depth, facing the
        // prompt so it stays within reach. Only the yaw turns it: with its pitch, a tilted container (a machine door)
        // aims the teleport into geometry.
        double depth = Math.Max(container.Class.PromptLocation.X, 0) + LootTeleportDistance;
        Vector3D front = new Rotator(0, container.Rotation.Yaw, 0).Rotate(new Vector3D(depth, 0, 0));
        Vector3D destination = new(container.Location.X + front.X, container.Location.Y + front.Y, container.Location.Z + LootTeleportLift);
        Vector3D prompt = container.Prompt;
        return Teleport(destination, Math.Atan2(prompt.Y - destination.Y, prompt.X - destination.X));
    }

    /// <summary>Spawns a container in front of the character, its prompt turned towards it.</summary>
    /// <param name="type">The container's class.</param>
    /// <param name="container">The spawned container.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal SpawnLoot(LootContainerClass type, out LootContainer? container)
    {
        ArgumentNullException.ThrowIfNull(type);
        container = null;
        if (Phase != DeliveryPhase.Possessed)
        {
            return AdminRefusal.NotPossessed;
        }

        Vector3D feet = CharacterPosition ?? _member.Spawn.Location;
        double yaw = CharacterYaw ?? (_member.Spawn.Yaw * Math.PI / 180);
        Vector3D location = new(Math.Round(feet.X + (SpawnedLootDistance * Math.Cos(yaw))), Math.Round(feet.Y + (SpawnedLootDistance * Math.Sin(yaw))),
            Math.Round(feet.Z));

        // The prompt lies at its class's offset from the container; turn that offset back towards the character.
        double promptHeading = Math.Atan2(type.PromptLocation.Y, type.PromptLocation.X) * 180 / Math.PI;
        double containerYaw = (yaw * 180 / Math.PI) + 180 - (Math.Abs(type.PromptLocation.X) + Math.Abs(type.PromptLocation.Y) < 1 ? 0 : promptHeading);
        containerYaw = ((containerYaw % 360) + 360) % 360;
        container = _raid.Loot.Spawn(type, location, new Rotator(0, Math.Round(containerYaw, 1), 0));
        return container is null ? AdminRefusal.NoContainerIds : AdminRefusal.None;
    }

    /// <summary>
    /// Spawns an item stack in front of the character as a pickup anyone may take (<see cref="WorldPickups.Spawn"/>), which
    /// falls to the ground there like an item the character drops. The item and quantity are checked as the Host's console checks an added stack: a known technical name, the quantity within its stack size.
    /// </summary>
    /// <param name="technicalName">The item's technical name.</param>
    /// <param name="quantity">The stack's amount.</param>
    /// <param name="spawned">The spawned pickup.</param>
    /// <param name="stackSize">The item's largest stack, once the name is known; 0 otherwise.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal SpawnItem(string technicalName, long quantity, out WorldPickup? spawned, out long stackSize)
    {
        ArgumentNullException.ThrowIfNull(technicalName);
        spawned = null;
        stackSize = 0;
        LoadoutDefinitions items = _raid.GameData.Items.Definitions;
        if (!items.AssetIds.TryGetValue(technicalName, out long assetId) || !items.ByAsset.TryGetValue(assetId, out ItemDescription? item))
        {
            return AdminRefusal.NoSuchItem;
        }

        stackSize = item.Stackable ? item.MaxAmount : 1;
        if (!items.SupportsCarriedItem(assetId))
        {
            return AdminRefusal.ItemNotCarried;
        }

        if (quantity <= 0 || quantity > stackSize)
        {
            return AdminRefusal.InvalidQuantity;
        }

        AdminRefusal refusal = VitalsRefusal();
        if (refusal != AdminRefusal.None)
        {
            return refusal;
        }

        if (_families.Of<PlayerPickups>().ChannelsFull)
        {
            return AdminRefusal.NoPickupChannels;
        }

        double halfHeight = PlayerStartCapsule.Group.HalfHeight;
        Vector3D feet = CharacterPosition ?? _member.Spawn.Location with { Z = _member.Spawn.Location.Z - halfHeight };
        double yaw = CharacterYaw ?? (_member.Spawn.Yaw * Math.PI / 180);
        ContainerItem stack = new(checked((ushort)items.UsableIndex(assetId)), Guid.NewGuid(), checked((int)quantity), 1);
        spawned = _raid.Pickups.Spawn(_member.Id, stack, _raid.Release(_member, feet, yaw * 180 / Math.PI), _raid.WorldSeconds(_raid.Clock()));
        return AdminRefusal.None;
    }

    /// <summary>Spawns an ARC in front of the character at about head height, facing it.</summary>
    /// <param name="type">The ARC.</param>
    /// <param name="arc">The spawned ARC.</param>
    /// <param name="distanceMetres">How far in front of the character, in metres, over the ground there; null for as near as the ARC's size allows.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal SpawnArc(ArcClass type, out WorldArc? arc, double? distanceMetres = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        arc = null;
        if (Phase != DeliveryPhase.Possessed)
        {
            return AdminRefusal.NotPossessed;
        }

        if (!_raid.GameData.ArcBuilds.ContainsKey(type))
        {
            return AdminRefusal.NoArcData;
        }

        Vector3D feet = CharacterPosition ?? _member.Spawn.Location;
        double yaw = CharacterYaw ?? (_member.Spawn.Yaw * Math.PI / 180);
        IArcMovement? movement = _raid.GameData.ArcPopulation.MovementOf(type);
        double body = movement?.BodyRadius ?? 0;
        double legs = movement is ArcWalkingProfile walking ? walking.FeetRadius + body : 0;
        double distance = distanceMetres is { } metres
            ? metres * 100
            : Math.Max(Math.Max(SpawnedArcDistance, SpawnedArcBodies * body), legs);
        arc = _raid.Arcs.SpawnAway(type, feet, yaw, distance, Math.Max(SpawnedArcHeight, SpawnedArcBodies / 2 * body), overGround: distanceMetres is not null);
        return arc is null ? AdminRefusal.NoArcIds : AdminRefusal.None;
    }

    /// <summary>
    /// Extracts the player on the spot: at the next tick their round ends as if an elevator had left with them inside,
    /// so they keep their whole loadout.
    /// </summary>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal Extract()
    {
        if (Phase != DeliveryPhase.Possessed)
        {
            return AdminRefusal.NotPossessed;
        }

        if (_member.Vitals.IsDead)
        {
            return AdminRefusal.Dead;
        }

        return _departure.Request() ? AdminRefusal.None : AdminRefusal.Departed;
    }

    /// <summary>
    /// Makes the player vanish or shows them again (<see cref="RaidPlayer.Vanished"/>): ARCs forget them at their next
    /// look, and the other players' clients drop their character until they show again.
    /// </summary>
    /// <param name="vanish">Whether they vanish; null toggles.</param>
    /// <param name="vanished">Whether they are vanished now.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal Vanish(bool? vanish, out bool vanished)
    {
        vanished = _member.Vanished;
        if (_member.Departed)
        {
            return AdminRefusal.Departed;
        }

        vanished = vanish ?? !vanished;
        _member.Vanished = vanished;
        return AdminRefusal.None;
    }

    /// <summary>
    /// Makes the player's character invulnerable or ends it (<see cref="RaidPlayer.Invulnerable"/>). One who is downed stays
    /// down until revived.
    /// </summary>
    /// <param name="on">Whether nothing hurts the character from now on.</param>
    /// <param name="downed">Whether the character is downed.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal God(bool on, out bool downed)
    {
        downed = _member.Vitals.IsDbno;
        if (_member.Departed)
        {
            return AdminRefusal.Departed;
        }

        if (_member.Vitals.IsDead)
        {
            return AdminRefusal.Dead;
        }

        _member.Invulnerable = on;
        return AdminRefusal.None;
    }

    /// <summary>
    /// Makes an ARC fire one full pattern at this player's character now, whatever its alertness (see
    /// <see cref="WorldArcs.ForceFire"/>).
    /// </summary>
    /// <param name="index">The ARC's number.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal ForceArcFire(int index)
    {
        if (Phase != DeliveryPhase.Possessed)
        {
            return AdminRefusal.NotPossessed;
        }

        if (_departure.Departed)
        {
            return AdminRefusal.Departed;
        }

        if (RaidOperator.Arc(_raid, index) is not { } arc)
        {
            return AdminRefusal.NoSuchArc;
        }

        return _raid.Arcs.ForceFire(arc, _player.AiTarget) ? AdminRefusal.None : AdminRefusal.ArcCannotFire;
    }

    /// <summary>
    /// Deals damage to the character's body as any hit does (through <see cref="RaidWorld.PlayerDamage"/>, which logs it):
    /// the shield mitigates it and takes its share, and the last health downs the character (or, when damage is not lethal,
    /// health stops at the rules' health floor). The client is shown it as a hit from no one, coming from and landing where
    /// the character is. It hurts an invulnerable character too.
    /// </summary>
    /// <param name="amount">The damage before the shield and the player damage multiplier.</param>
    /// <param name="type">The damage type.</param>
    /// <param name="outcome">What the hit did; null when refused.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal Damage(double amount, ArcDamageType type, out PlayerDamageOutcome? outcome)
    {
        outcome = null;
        AdminRefusal refusal = VitalsRefusal();
        if (refusal != AdminRefusal.None)
        {
            return refusal;
        }

        PlayerHit hit = new(type, amount, ArmorZone.Body, _raid.GameData.PlayerHitZones.ZoneMultiplier(ArmorZone.Body));
        Vector3D at = RelevancePosition;
        outcome = _raid.PlayerDamage.Apply(_member, hit, "operator", new PlayerHitSource(0, null, null, at, at, default, _raid.GameData.Data.Names.BulletDamageTag),
            PlayerDeathCause.Operator);
        return AdminRefusal.None;
    }

    /// <summary>Heals the character (<see cref="PlayerVitals.Heal"/>), which must be up.</summary>
    /// <param name="amount">Health to give; null heals to full health.</param>
    /// <param name="healed">The health given.</param>
    /// <param name="health">The character's health afterwards.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal Heal(double? amount, out double healed, out double health)
    {
        PlayerVitals vitals = _member.Vitals;
        AdminRefusal refusal = VitalsRefusal();
        if (refusal == AdminRefusal.None && vitals.Status != PlayerStateStatus.Alive)
        {
            refusal = vitals.IsDead ? AdminRefusal.Dead : AdminRefusal.Downed;
        }

        healed = refusal == AdminRefusal.None ? vitals.Heal(amount ?? vitals.MaxHealth) : 0;
        health = vitals.Health;
        return refusal;
    }

    /// <summary>
    /// Downs the character with its full downed health (<see cref="PlayerVitals.Down"/>), whether or not damage is lethal:
    /// it bleeds out unless revived, or lies there until then when it is invulnerable.
    /// </summary>
    /// <param name="dbnoHealth">The character's downed health afterwards.</param>
    /// <param name="invulnerable">Whether the character is invulnerable.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal Down(out double dbnoHealth, out bool invulnerable)
    {
        invulnerable = _member.Invulnerable;
        AdminRefusal refusal = VitalsRefusal();
        if (refusal == AdminRefusal.None && !_member.Vitals.Down())
        {
            refusal = AdminRefusal.NotAlive;
        }

        dbnoHealth = _member.Vitals.DbnoHealth;
        return refusal;
    }

    /// <summary>Kills the character (<see cref="PlayerVitals.Kill"/>), whether or not damage is lethal: one who is up goes down and dies at once.</summary>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal Kill()
    {
        AdminRefusal refusal = VitalsRefusal();
        if (refusal != AdminRefusal.None)
        {
            return refusal;
        }

        return _member.Vitals.Kill() ? AdminRefusal.None : AdminRefusal.Dead;
    }

    /// <summary>Revives the downed character (<see cref="PlayerVitals.Revive"/>): it gets up with the revive health.</summary>
    /// <param name="health">The character's health afterwards.</param>
    /// <returns>Why it could not, or <see cref="AdminRefusal.None"/>.</returns>
    public AdminRefusal Revive(out double health)
    {
        AdminRefusal refusal = VitalsRefusal();
        if (refusal == AdminRefusal.None && !_member.Vitals.Revive())
        {
            refusal = AdminRefusal.NotDowned;
        }

        health = _member.Vitals.Health;
        return refusal;
    }

    private AdminRefusal VitalsRefusal()
    {
        if (Phase != DeliveryPhase.Possessed)
        {
            return AdminRefusal.NotPossessed;
        }

        return _departure.Departed ? AdminRefusal.Departed : AdminRefusal.None;
    }

    // Sends a pending teleport's frame, then holds the other frames until the client reports from the destination
    // (two reports in a row nearer to it than to where the character was) or the wait runs out. Returns whether the
    // character's ordinary frames must wait.
    private bool ServiceTeleport(ReliableSender sender, double now)
    {
        if (_teleport is not { } teleport)
        {
            return false;
        }

        if (teleport.Frame == 0)
        {
            // The character's own setup frames (its first frame and held-item links) go first.
            if (_frames.Frame == 0 || (_player.HeldItems.Count > 0 && !_frames.ItemsLinked))
            {
                return false;
            }

            if (InputFrame is not { } latest || latest <= _frames.Frame || latest > PawnBlackboardFrames.LastTick || _frames.Pending(sender)
                || _member.Weapons.HoldsFrames(latest) || !_frames.SendRest(this, sender, latest, teleport.Position, teleport.Yaw, now))
            {
                return true;
            }

            Teleports++;
            _teleport = teleport with { Frame = latest, SentAt = now };
            return true;
        }

        if (now - teleport.SentAt < TeleportConfirmSeconds
            && (InputFrame is not { } reported || reported <= teleport.Frame + 1 || !Arrived(reported) || !Arrived(reported - 1)))
        {
            return true;
        }

        // The client reports from the destination: the character's simulation starts there again, as the frame put it.
        // The first tick that read a report from there runs again as the restart's first.
        if (InputFrame is { } arrived && arrived > teleport.Frame + 1 && Arrived(arrived) && Arrived(arrived - 1) && _input.Position(arrived - 1) is { } there)
        {
            if (_frames.Movement is { } movement)
            {
                movement.Restart(Math.Max(teleport.Frame, arrived - 3), there, teleport.Yaw);
                while (movement.Frame + 1 < arrived)
                {
                    movement.Advance(_input, _member.Weapons.Armed);
                }
            }
        }

        _teleport = null;
        return false;

        // A character that already stood at the destination has no way to get nearer to it.
        bool Arrived(uint frame) => _input.Position(frame) is { } position
            && (DistanceSquared(position, teleport.Position) < DistanceSquared(position, teleport.From)
                || DistanceSquared(teleport.From, teleport.Position) < SamePlace * SamePlace);
    }

    private static double DistanceSquared(Vector3D a, Vector3D b) =>
        ((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z));

    // A teleport, by an operator or back to a checkpoint: destination, heading in radians and the place the character left; once its frame is sent,
    // the frame's input frame and when it was sent.
    private readonly record struct PendingTeleport(Vector3D Position, double Yaw, Vector3D From, uint Frame = 0, double SentAt = 0);
}
