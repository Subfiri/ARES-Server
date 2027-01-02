using System.Collections.Immutable;
using System.Globalization;
using Ares.Raid.Transport;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Players;

/// <summary>
/// One player's actor channels after Join: exports, controller/player state and HUD before world play,
/// then the squad, character, components and restart; after possession, input acknowledgements, the first blackboard frame,
/// level streaming requests, ability grants, the doors and ladders of visible cells, the loot containers, the items
/// lying in the world, the ways out, and the other players of the raid with their movement and their bodies;
/// once the player leaves through one or their character dies, the end of their round.
/// </summary>
public sealed partial class PlayerChannels : IPlayerChannels, IPlayerChannelsContext
{
    /// <summary>The most names <see cref="IgnoredCalls"/> keeps apart.</summary>
    public const int MaxIgnoredCallNames = 128;

    // The name under which IgnoredCalls counts the calls by all further names.
    private const string OtherIgnoredCalls = "other";

    // Time after a breach succeeds during which no pawn frame is sent, so the client keeps its Succeeded
    // interaction event long enough to play the ending.
    internal const double BreachEndingSeconds = 2.0;

    internal const int MaxLootStartsPerCheck = 8;
    internal const double LootRelevanceInterval = 0.25;
    internal const int InteractionRequestLog = 40;

    private const double LevelStreamingSettleSeconds = 5.0;
    private const double AsyncLoadInterval = 2.0;
    private const int AsyncLoadLimit = 30;

    // The game's own update interval (GameStateBase.ServerWorldTimeSecondsUpdateFrequency). The client averages the last
    // updates, up to 250 of them, so slower updates leave its server clock behind for as much longer after a stall.
    private const double WorldTimeInterval = 0.1;

    private const int AbilityExportsPerBunch = 3;

    // Bunches that wait on the control channel from which on no other family gets its turn. Its queue ends at 255.
    private const int MostWaitingNames = 128;

    private const ulong FirstAbilityGuid = 0x100001;
    private const ulong FirstGadgetAbilityGuid = 0x190001;

    private readonly RaidWorld _raid;
    private readonly RaidPlayer _member;
    private readonly WorldPlayer _player;
    private readonly PlayerLogin _login;
    private readonly (int Channel, ulong Guid)[] _bindings;

    private HashSet<ulong> _mapped = [];
    private HashSet<string> _visibleLevels = new(StringComparer.Ordinal);
    private double? _visibleLevelsChangedAt;
    private int _visibleLevelsRevision;

    // The placed levels the client reported, each with the package name the client gave it.
    private ImmutableDictionary<string, string> _placedLevelNames = ImmutableDictionary.Create<string, string>(StringComparer.Ordinal);
    private bool _surrenderToCommit;
    private bool _giveUpToCommit;
    private bool _readyToSpectateToCommit;
    private Dictionary<string, int> _ignoredCalls = new(StringComparer.Ordinal);

    private InputHistory _input = new();
    private InputPace _pace = new();
    private ReliableKey[] _inputAckKeys = [];
    private bool _correctionExported;
    private uint? _inputAckSent;
    private double? _asyncLoadAt;
    private int _asyncLoads;
    private ReliableKey[] _abilityKeys = [];
    private ulong[]? _abilityDefaults;
    private bool _abilitiesGranted;
    private int _abilityArrayKey;
    private int _nextAbilityId;
    private string? _gadgetAbility;
    private int? _gadgetAbilityId;
    private string? _namedGadgetAbility;
    private ulong _namedGadgetAbilityGuid;
    private ulong _nextGadgetAbilityGuid = FirstGadgetAbilityGuid;
    private readonly Dictionary<string, ulong> _namedGadgetAbilities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _namedGadgetPackages = new(StringComparer.Ordinal);
    private ReliableKey? _gadgetAbilityNaming;
    private double _pawnSpawnedAt;
    private bool _spawnInEffectRemoved;
    private ShownEffects _effects;
    private IReadOnlyDictionary<string, ulong> _healingEffectDefaults = new Dictionary<string, ulong>();
    private Dictionary<int, int> _healingEffects = [];
    private Guid? _cancelledUse;
    private long? _defibTargetId;
    private double _worldTimeDueAt;

    private List<InteractionRequest> _requests = [];
    private List<InventoryRequest> _inventoryRequests = [];
    private List<WeaponInput> _weaponRequests = [];
    private PlayerPawnFrames _frames = new();
    private BoundedLog _unknownRequests = new(InteractionRequestLog);
    private BoundedLog _rejectedInventory = new(InteractionRequestLog);
    private BoundedLog _refusedRequests = new(InteractionRequestLog);
    private InteractionRequest? _lastLoggedRequest;

    // The interaction whose press was last refused for its distance.
    private ulong? _outOfReach;
    private PlayerFamilies _families;
    private PlayerBullets _bullets = new();
    private PlayerDeparture _departure = new();

    /// <summary>Creates the channels of a joined player.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="member">The player's raid state: inventory, weapons and profiles.</param>
    /// <param name="player">The player's actors.</param>
    /// <param name="login">What the player's login gives its actors.</param>
    public PlayerChannels(RaidWorld raid, RaidPlayer member, WorldPlayer player, PlayerLogin login)
    {
        _raid = raid ?? throw new ArgumentNullException(nameof(raid));
        _member = member ?? throw new ArgumentNullException(nameof(member));
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _login = login ?? throw new ArgumentNullException(nameof(login));
        _bindings = [(ChannelLayout.Controller, player.Controller), (ChannelLayout.PlayerState, player.PlayerState), (ChannelLayout.Pawn, player.Pawn)];
        _effects = new ShownEffects(raid.State, player);
        _families = new PlayerFamilies(raid);
        _popupsSent = member.Experience.PopupsEnd;
        _healingCloudSequence = member.RevivalCloud?.EffectSequence ?? 0;
        member.Weapons.DefibTargetVitals = item => DefibTarget(item)?.Healing.Vitals ?? new RaiderVitals(1, 1, false, 0, 0, false, false);
        member.Weapons.OtherVitals = (item, character) => HealTarget(item, character)?.ItemVitals();
    }

    /// <summary>Latest client input frame read; input ahead of the raid's clock is not (<see cref="InputPace"/>).</summary>
    public uint? InputFrame { get; private set; }

    /// <inheritdoc />
    RaidWorld IPlayerChannelsContext.Raid => _raid;

    /// <inheritdoc />
    RaidPlayer IPlayerChannelsContext.Member => _member;

    /// <inheritdoc />
    WorldPlayer IPlayerChannelsContext.Player => _player;

    /// <inheritdoc />
    Vector3D IPlayerChannelsContext.RelevancePosition => RelevancePosition;

    /// <inheritdoc />
    bool IPlayerChannelsContext.InteractorExported => _frames.InteractorExported;

    // Where the player is for relevance: a teleport's destination, else the latest reported position, else the spawn.
    private Vector3D RelevancePosition => _teleport is { } teleport ? teleport.Position
        : InputFrame is { } latest && _input.Position(latest) is { } position ? position : _member.Spawn.Location;

    /// <inheritdoc />
    public IPlayerChannels Copy()
    {
        PlayerChannels copy = (PlayerChannels)MemberwiseClone();
        copy._mapped = [.. _mapped];
        copy._visibleLevels = new HashSet<string>(_visibleLevels, StringComparer.Ordinal);
        copy._ignoredCalls = new Dictionary<string, int>(_ignoredCalls, StringComparer.Ordinal);
        copy._input = _input.Copy();
        copy._pace = _pace.Copy();
        copy._requests = [.. _requests];
        copy._inventoryRequests = [.. _inventoryRequests];
        copy._weaponRequests = [.. _weaponRequests];
        copy._unknownRequests = _unknownRequests.Copy();
        copy._rejectedInventory = _rejectedInventory.Copy();
        copy._refusedRequests = _refusedRequests.Copy();
        copy._effects = _effects.Copy();
        copy._families = _families.Copy();
        copy._bullets = _bullets.Copy();
        copy._frames = _frames.Copy();
        copy._departure = _departure.Copy();
        copy._emotes = _emotes.Copy();
        copy._namedAnimations = new Dictionary<string, ReliableKey>(_namedAnimations, StringComparer.Ordinal);
        copy._fieldWork = _fieldWork.Copy();
        copy._healingEffects = new Dictionary<int, int>(_healingEffects);
        copy._burnsShown = new Dictionary<string, (double StartedAt, int Id)>(_burnsShown, StringComparer.Ordinal);
        copy._tagsSent = new Dictionary<ulong, (long Sequence, double LastSentAt)>(_tagsSent);
        return copy;
    }

    /// <inheritdoc />
    public void Acknowledge(ChannelIo io, NotificationHeader header)
    {
        ArgumentNullException.ThrowIfNull(io);
        io.Sender.Acknowledge(header);
        _frames.Acknowledged(io.Sender);
        AcknowledgeEmotes(io.Sender);
        while (Advance(io.Sender))
        {
        }

        // Accept client bunches on a channel once its own open is acknowledged.
        foreach ((int channel, _) in _bindings)
        {
            if (io.Sender.OpenAcknowledged.Contains(channel) && !io.Receiver.IsRegistered(channel))
            {
                io.Receiver.RegisterActor(channel);
            }
        }
    }

    /// <inheritdoc />
    public void Service(ChannelIo io, double now)
    {
        ArgumentNullException.ThrowIfNull(io);
        if (Phase < DeliveryPhase.PlayerOpensReady)
        {
            return;
        }

        ServiceContent(io, now);

        // Last, so that it takes only the room the rest leaves in the packet.
        ServiceWorldTime(io.Sender, now);
    }

    // Whether the next family gets its turn. Each says a few dozen names at a time, and all of them together are more than the control
    // channel's queue holds, so while the client answers slowly the later ones wait: a full queue drops the client.
    private static bool HasRoomForNames(ReliableSender sender) => sender.Waiting(0) < MostWaitingNames;

    // What the player's client is due, in order.
    private void ServiceContent(ChannelIo io, double now)
    {
        ServiceAppearance(io.Sender);
        ServiceLevelCopies(io.Sender, now);
        if (Phase != DeliveryPhase.Possessed)
        {
            // Map actors (doors, loot, other players...) replicate while the client loads,
            // once the HUD is assigned: their BeginPlay sets up screen helpers. Using them waits for possession.
            _raid.AdvanceWithoutTicks(now);
            foreach (IPlayerFamily family in _families.All.TakeWhile(_ => HasRoomForNames(io.Sender)))
            {
                family.Service(this, io.Sender, now);
            }

            return;
        }

        if (_departure.Departed)
        {
            // The departure ended the character's shock, holds, burns, gas, freezing and lightning, which its client still has to be shown.
            ServiceElectrified(io.Sender, now);
            ServiceGrabbed(io.Sender, now);
            ServiceBurning(io.Sender);
            ServiceGassed(io.Sender, now);
            ServiceFreezing(io.Sender);
            ServiceLightningEffect(io.Sender, now);
            _departure.Service(this, _families, io.Sender, now);
            return;
        }

        ServiceInputAcknowledgement(io.Sender);
        ServiceCheckpoint(io.Sender);
        if (!ServiceTeleport(io.Sender, now))
        {
            using LoopProfile.Timer frames = _raid.FramesSection.Time();
            ServiceKnockback(io.Sender, now);
            _frames.Service(this, _input, io.Sender, now);
            ServiceRam(now);
        }

        ServiceStreaming(io.Sender, now);
        ServiceSpawnInEffect(io.Sender, now);
        ServiceAbilities(io.Sender);
        ServiceSkillEffects(io.Sender, now);
        ServiceHealingEffects(io.Sender);
        ServiceElectrified(io.Sender, now);
        ServiceGrabbed(io.Sender, now);
        ServiceSeated(io.Sender, now);
        ServiceCarrying(io.Sender);
        ServiceGassed(io.Sender, now);
        ServiceCarriedLoad(io.Sender, now);
        ServiceShieldSlowdown(io.Sender, now);
        ServiceStamina(io.Sender, now);
        ServiceBurning(io.Sender);
        ServiceFreezing(io.Sender);
        ServiceLightningEffect(io.Sender, now);
        ServiceDowned(io.Sender, now);
        ServiceCrabbed(io.Sender);
        ServiceEmote(io.Sender);
        ServiceFieldWork(io.Sender);
        ServiceTagging(io.Sender, now);
        ServicePlayableArea(io.Sender);
        ServiceTimeAnnouncements(io.Sender, now);
        ServiceShutdownTimes(io.Sender);
        _raid.AdvanceWithoutTicks(now);
        foreach (IPlayerFamily family in _families.All.TakeWhile(_ => HasRoomForNames(io.Sender)))
        {
            using LoopProfile.Timer timer = _raid.FamilySections.For(family.GetType()).Time();
            family.Service(this, io.Sender, now);
        }

        ServiceExperience(io.Sender);
        _departure.Service(this, _families, io.Sender, now);
    }

    /// <inheritdoc />
    public double ServerSeconds(double now) => _raid.WorldSeconds(now);

    /// <inheritdoc />
    public void ActorChannelFailed(int channel)
    {
        _areaNotFound |= channel == ChannelLayout.PlayableArea;

        // The family whose channel it is takes it.
        _ = _families.All.Any(family => family.ChannelFailed(this, channel));
    }

    /// <inheritdoc />
    public void Commit()
    {
        // A surrender kills the character, up or downed; a give-up only a downed one. Its death exit follows. A character
        // that left with an elevator is out of the raid already. The life log takes each request before what it does.
        LogLifeRequest(_surrenderToCommit, PlayerLifeLog.SurrenderReceived);
        LogLifeRequest(_giveUpToCommit, PlayerLifeLog.GiveUpReceived);
        LogLifeRequest(_readyToSpectateToCommit, PlayerLifeLog.ReadyToSpectateReceived);
        _readyToSpectateToCommit = false;
        if (_surrenderToCommit && !_departure.Departed)
        {
            _member.Vitals.Kill(PlayerDeathCause.Surrendered);
        }

        if (_giveUpToCommit && !_departure.Departed)
        {
            _member.Vitals.GiveUp();
        }

        (_surrenderToCommit, _giveUpToCommit) = (false, false);

        if (_possessionToCommit)
        {
            _raid.State.AcknowledgePossession(_player);
            _possessionToCommit = false;
        }

        double now = _raid.Clock();
        ReadDueInput(now);
        _emotes.Commit(_member, _clientEmotes, _raid.GameData.Emotes.Selfies, now, _raid.WorldSeconds(now));
        _raid.Pickups.Expire(now);
        if (_departure.Departed)
        {
            // The player left with an elevator: their input no longer acts or moves in the raid.
            _requests.Clear();
            _inventoryRequests.Clear();
            _weaponRequests.Clear();
            _families.Of<PlayerPings>().Forget();
            CommitFieldWork(now);
            return;
        }

        if (_member.Vitals.IsDead)
        {
            // A dead player's input no longer acts: their items are their body's. The body's simulation runs on.
            _requests.Clear();
            _inventoryRequests.Clear();
            _weaponRequests.Clear();
            _cancelledUse = null;
        }

        ReturnGun(now);
        // Taken before they are handled: when one fails, the next packet must not repeat it and those before it.
        foreach (InteractionRequest request in Taken(ref _requests))
        {
            HandleRequest(request, now);
        }

        foreach (ITimedFamily family in _families.Timed)
        {
            family.FollowInput(this, now);
        }

        List<InventoryRequest> inventoryRequests = Taken(ref _inventoryRequests);
        if (Phase == DeliveryPhase.Possessed)
        {
            foreach ((uint frame, InventoryCommand command) in inventoryRequests)
            {
                if (_member.Inventory.Apply(command, out string? rejection))
                {
                    InventoryMoves++;
                    _families.Of<PlayerPickups>().PlaceDrops(this, now);
                }
                else
                {
                    RejectedInventoryRequests++;
                    _rejectedInventory.Add($"{command.Type} {Slot(command.From)}->{Slot(command.To)} x{command.Amount} {rejection}@{frame}");
                }

                _frames.InventoryChangedAt(frame);
            }
        }

        CommitFieldWork(now);
        CommitAmbush();
        if (_cancelledUse is { } cancelled)
        {
            _member.Weapons.CancelUse(cancelled);
            _cancelledUse = null;
        }

        bool stunned = Stunned(now);
        bool held = Held(now);
        EndBlockedAttack(stunned, held);
        if (Phase == DeliveryPhase.Possessed && _frames.Frame != 0 && InputFrame is { } latest)
        {
            // Late input frames revise the ticks they reach, even when no newer frame arrived. Each newly simulated frame
            // moves with the weapon its own input left in the character's hands, an equip request waits while the frame
            // before it blocks equipping, and a reload stops while that frame blocks reloading. A stun blocks both, and firing;
            // an ARC that holds on blocks reloading and firing.
            FeedVitals();
            FeedStamina(now);
            FeedPush();
            _frames.Movement?.Revise(_input);
            if (latest > InputHistory.MostSkippedFrames)
            {
                _frames.Movement?.SkipTo(latest - InputHistory.MostSkippedFrames);
            }

            Queue<WeaponInput> weapons = new(_weaponRequests.Where(input => input.Frame < latest).OrderBy(input => input.Frame));
            _weaponRequests.RemoveAll(input => input.Frame < latest);
            while (_frames.Movement is { } movement && movement.Frame + 1 < latest)
            {
                while (weapons.TryPeek(out WeaponInput input) && input.Frame <= movement.Frame + 1)
                {
                    ApplyWeapons(weapons.Dequeue(), movement, stunned, held, now);
                }

                movement.Advance(_input, _member.Weapons.Armed, _member.Weapons.TakeHeldItem());
                FeedFalls();
                FeedGrapplingHook();
                WatchStuck(movement, stunned, held, now);
            }

            FeedCrawling();

            foreach (WeaponInput input in weapons)
            {
                ApplyWeapons(input, _frames.Movement, stunned, held, now);
            }

            // Completed healing item uses take effect, then the healing running on the character catches up with the newest
            // frame its weapons reached.
            foreach (CompletedUse use in _member.Weapons.TakeCompletedUses())
            {
                if (use.Item.Kind == HealingEffectKind.Revive && DefibTarget(use.Item) is { } target)
                {
                    if (!_member.Healing.CompleteDefib(use, target.Id, target.Vitals))
                    {
                        continue;
                    }

                    _raid.Revived(_member, target, use.Item);
                    target.RevivalCloud?.Trigger(target.Vitals, _raid.WorldSeconds(now), target.Motion?.Motion.Position);
                }
                else
                {
                    Heal(use, now);
                }
            }

            bool canAct = _member.Vitals.Status == PlayerStateStatus.Alive;
            foreach (PlacedMine placed in _member.Weapons.TakePlacedMines())
            {
                if (canAct)
                {
                    _raid.PutDown(_member, placed, now);
                }
            }

            foreach (PlacedTrap placed in _member.Weapons.TakePlacedTraps())
            {
                if (canAct)
                {
                    _raid.PutDown(_member, placed, now);
                }
            }

            foreach (PlacedTrap placed in _member.Weapons.TakePlacedTraps())
            {
                _raid.PutDown(_member, placed, now);
            }

            foreach (string item in _member.Weapons.TakeUsedRemotes())
            {
                _ = _raid.Traps.Trigger(_member.Id, item, _raid.WorldSeconds(now));
            }

            if (_member.Inventory.HasEmptyStacks)
            {
                _member.Inventory.DropEmptyStacks(item => _raid.Traps.Waits(_member.Id, _raid.GameData.Data.Items.All[item].TechnicalName));
            }

            foreach (PlacedDoorBlocker placed in _member.Weapons.TakePlacedDoorBlockers())
            {
                _raid.PutDown(_member, placed);
            }

            foreach (PlacedBarricade placed in _member.Weapons.TakePlacedBarricades())
            {
                if (canAct)
                {
                    _raid.PutDown(_member, placed, now);
                }
            }

            foreach (PutUpZipline placed in _member.Weapons.TakePutUpZiplines())
            {
                if (canAct)
                {
                    _raid.PutDown(_member, placed, now);
                }
            }

            foreach (PlacedBeacon placed in _member.Weapons.TakePlacedBeacons())
            {
                if (canAct)
                {
                    _raid.Beacons.Place(_member.Id, placed, _raid.WorldSeconds(now));
                }
            }

            foreach (ThrownGrenade thrown in _member.Weapons.TakeThrownGrenades())
            {
                if (canAct)
                {
                    _raid.ThrowGrenade(_member, thrown, _input.View(thrown.Frame), now);
                }
            }

            if (_member.Weapons.TakeRemoteDetonate() && canAct)
            {
                _ = _raid.RemoteDetonateTriggerNades(_member.Id, now);
            }

            _member.Healing.Advance(latest - 1);
            UpdateDefibTarget();
            FollowReportedMoves(now);
        }
        else
        {
            ClearDefibTarget();
            _weaponRequests.Clear();
            // A push ends for a character whose client does not play it yet, rather than waiting for it to.
            _member.TakePush();
        }

        // After the weapon inputs, which fire the shots the hits come from. Bullets already in the air when the player died
        // still land.
        _bullets.Commit(_raid.BulletHits, _member.Weapons, InputFrame ?? 0, now);
        CommitPings(now);
        _frames.PublishMotion(this, _input, now);
    }

    /// <inheritdoc />
    public void Closed(bool serverError = false)
    {
        // Whatever the player searched or had open is free for the others again. The failure that dropped the player may have
        // left their state half changed, so each step runs whatever comes of the others, and last the raid itself frees
        // what it still holds for them.
        Action[] steps =
        [
            () => LogLife(PlayerLifeLog.ConnectionClosed),
            .. _families.Timed.Select(family => (Action)(() => family.Release(this))),
            () => PlayerFieldWork.Stop(_member),
            DepartOrLeavePod,

            // Only after the departure: a way out whose time was up has taken the player along by then.
            () => _families.Of<PlayerExtractionPoints>().LetGo(this),
            () => _families.Of<PlayerHatches>().Depart(this),
            () => _frames.EndShownInteraction(_member),
            ClearDefibTarget,
            () => _raid.ReleaseHolds(_member.Id),
            serverError ? LeaveAfterError : LeaveOnceOver,
        ];
        List<Exception> failures = [];
        foreach (Action step in steps)
        {
            try
            {
                step();
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                failures.Add(error);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("Closing the player's channels failed", failures);
        }
    }

    // A way out that takes the player along does so without waiting for their client; else their pod is free for the others.
    private void DepartOrLeavePod()
    {
        if (!_departure.Departed && _raid.TakenAlong(_member, _raid.Clock()))
        {
            _member.Depart();
        }
        else
        {
            _families.Of<PlayerMultiProbes>().Leave(this, _raid.Clock());
        }
    }

    // Keeps the reservation valid while the end of round drains. Only a departure with an extraction point or the
    // character's death (a surrender kills it), followed by connection removal, takes the player out of the raid; a dead
    // character stays as the player's body. Nobody comes back to an onboarding raid: it starts over instead.
    private void LeaveOnceOver()
    {
        if (_member.Departed || _member.Vitals.IsDead || _raid.IsOnboarding)
        {
            _member.Leave();
        }
    }

    // The client cannot come back to the raid, so the player leaves it at once.
    private void LeaveAfterError()
    {
        _member.LeaveAfterError();
        if (_member.Returned)
        {
            LogLife(PlayerLifeLog.LoadoutReturned);
        }
    }

    // A request the client sent in the committed packet goes in the life log.
    private void LogLifeRequest(bool received, string step)
    {
        if (received)
        {
            LogLife(step);
        }
    }

    private void LogLife(string step) => _raid.LifeLog.Add(_member.Id, step, _raid.WorldSeconds(_raid.Clock()));

    // The requests waiting in a list, which is empty afterwards.
    private static List<T> Taken<T>(ref List<T> waiting)
    {
        List<T> taken = waiting;
        if (taken.Count > 0)
        {
            waiting = [];
        }

        return taken;
    }

    // The gun put away for an interaction comes back into the hands once that interaction is over.
    private void ReturnGun(double now)
    {
        if (_frames.TakeReequip(_raid.WorldSeconds(now)))
        {
            _member.Weapons.ReequipGun();
        }
    }

    private void HandleRequest(InteractionRequest request, double now)
    {
        // What can be looted sees every request first: a looting-menu close ends there, before its repeat is counted.
        if (_families.Looting.Any(family => family.ClosesMenu(this, request)))
        {
            return;
        }

        // A held press repeats on the following input frames; it is logged once.
        bool repeated = _lastLoggedRequest is { } logged && logged.Frame + 1 == request.Frame && logged.Target == request.Target && logged.Request == request.Request;
        _lastLoggedRequest = request;
        if (request.Target == 0)
        {
            if ((request.Request & PendulumInput.PressRequest) != 0 && !repeated)
            {
                _unknownRequests.Add($"0x0 {request.Request}@{request.Frame}");
            }

            return;
        }

        if ((request.Request & PendulumInput.PressRequest) != 0 && !repeated)
        {
            // The client starts the interaction itself at once, also one that is refused here.
            _frames.ForgetEndedInteraction();
        }

        bool stunned = Stunned(now);
        bool knockedBack = KnockedBack;
        if (stunned || knockedBack || !LifeAllows(request.Target))
        {
            // Nothing starts: no family takes the request. Without the life state for it the character's frames keep no focus
            // on the interaction, which ends the client's own attempt; a stunned or knocked back client ends it by itself.
            if (!repeated)
            {
                _refusedRequests.Add($"{(stunned ? nameof(ElectrifiedPhase.Stunned) : knockedBack ? nameof(KnockedBack) : _member.Vitals.Status.ToString())} 0x{request.Target:x} {request.Request}@{request.Frame}");
            }

            return;
        }

        if ((request.Request & PendulumInput.PressRequest) != 0)
        {
            if (OutOfReach(request.Target, request.Frame) is { } distance)
            {
                // As without the life state for it, the character's frames keep no focus on it, until the player is in reach. A
                // button still held then presses anew.
                _outOfReach = request.Target;
                _families.Of<PlayerLoot>().PressRefused();
                if (!repeated)
                {
                    _refusedRequests.Add($"OutOfReach {distance:F0} cm 0x{request.Target:x} {request.Request}@{request.Frame}");
                }

                return;
            }

            if (_outOfReach == request.Target)
            {
                _outOfReach = null;
                repeated = false;
            }

            if (HandsTooFull(request.Target))
            {
                _families.Of<PlayerLoot>().PressRefused();
                if (!repeated)
                {
                    _refusedRequests.Add($"{nameof(Carrying)} 0x{request.Target:x} {request.Request}@{request.Frame}");
                }

                return;
            }
        }

        if (_families.Of<PlayerArcs>().KeepsBusy(request))
        {
            return;
        }

        if ((request.Request & PendulumInput.PressRequest) != 0)
        {
            // A gun still to come back does so before the press can start the next interaction.
            ReturnGun(now);
            _frames.Pressed(request);
        }

        // The families take the request in turn until one ends it.
        foreach (IUsableFamily family in _families.Usable)
        {
            if (family.TryHandle(this, request, repeated, now))
            {
                break;
            }
        }
    }

    // How far the player is from an interaction that is out of their reach (IUsableFamily.ReachOf), else null. The place is the
    // one the client itself reports for the input frame or for its newest, so neither lag nor running counts against the player.
    // A client that reports a false place, or none, gets past this, as past everything else that goes by where its character
    // stands.
    private double? OutOfReach(ulong target, uint frame)
    {
        if (_families.Usable.Select(family => family.ReachOf(this, target)).FirstOrDefault(found => found is not null) is not { } reach
            || (_input.Position(frame) ?? InputPosition) is not { } pressed)
        {
            return null;
        }

        double distance = Math.Min(reach.From(pressed), reach.From(InputPosition ?? pressed));
        return distance > reach.Distance ? distance : null;
    }

    // Whether the character's life state lets it use an interaction: up, any; downed, only the ones the game lets a
    // downed character use (DownedInteractable); dead, none.
    private bool LifeAllows(ulong target) => _member.Vitals.Status switch
    {
        PlayerStateStatus.Alive => true,
        PlayerStateStatus.Dbno => _families.Usable.Any(family => family.UsableWhileDowned(this, target)),
        _ => false,
    };

    private void ServiceInputAcknowledgement(ReliableSender sender)
    {
        if (InputFrame is not { } frame || _inputAckKeys.Any(sender.Pending))
        {
            return;
        }

        if (!_correctionExported)
        {
            (ObjectExports exports, ulong correction) = WorldState.CorrectionExports(_player);
            _inputAckKeys = [sender.Queue(Bunches.Exports(exports, [correction]))];
            _correctionExported = true;
            return;
        }

        if (_inputAckSent == frame)
        {
            return;
        }

        StableSubobjectContent content = _raid.State.CorrectionContent(_player, frame, _inputAckSent is null);
        _inputAckKeys = [sender.Queue(Bunches.Actor(ChannelLayout.Controller, content.Write))];
        _inputAckSent = frame;
    }

    // The game state's world time and the time left in the raid, from the time its channel is open: the client's server
    // clock (elevator doors, holds, cooldowns) and its raid timer follow them. A lost update is not resent:
    // the next one replaces it, and a late one would set the clock back.
    private void ServiceWorldTime(ReliableSender sender, double now)
    {
        if (now < _worldTimeDueAt)
        {
            return;
        }

        sender.QueueUnreliable(Bunches.Actor(ChannelLayout.GameState, _raid.State.WorldTime(_raid.WorldSeconds(now), _raid.Timer.TimeLeft(now))),
            UnreliableContent.WorldTime);

        // Updates keep their cadence between ticks; after a gap it starts again from now.
        _worldTimeDueAt = now - _worldTimeDueAt < WorldTimeInterval ? _worldTimeDueAt + WorldTimeInterval : now + WorldTimeInterval;
    }

    // Asks the client to finish loading the levels around it, while streaming still changes and before the
    // character simulation starts; the client decides what it loads.
    private void ServiceStreaming(ReliableSender sender, double now)
    {
        if (_frames.Frame != 0 || _asyncLoads >= AsyncLoadLimit
            || (_asyncLoadAt is { } last && (now - last < AsyncLoadInterval || (_visibleLevelsChangedAt is { } changed && now - changed >= LevelStreamingSettleSeconds))))
        {
            return;
        }

        RpcCodec calls = _raid.State.Replication.Calls(_raid.State.Objects(_mapped));
        sender.Queue(Bunches.Actor(ChannelLayout.Controller, calls.Call(PlayerClasses.PlayerController.Class, FunctionNames.ClientSetBlockOnAsyncLoading, new Dictionary<string, object?>(), RpcDirection.Client)));
        _asyncLoadAt = now;
        _asyncLoads++;
    }

    // Ends the spawn-in effect once it has lasted its time, which returns the character's input. The client has
    // possessed the character by then, so its body stays turned to the view direction it possessed with.
    private void ServiceSpawnInEffect(ReliableSender sender, double now)
    {
        if (_spawnInEffectRemoved || now - _pawnSpawnedAt < SpawnInEffect.Seconds)
        {
            return;
        }

        _effects.RemoveSpawnIn(sender);
        _spawnInEffectRemoved = true;
    }

    // Exports the class defaults of the Raider's abilities and of the healing items' effects, then grants the abilities
    // and keeps the owning client's active gadget ability (such as the Photoelectric Cloak) in sync.
    private void ServiceAbilities(ReliableSender sender)
    {
        if (_abilityKeys.Any(sender.Pending))
        {
            return;
        }

        if (_abilitiesGranted)
        {
            ServiceGadgetAbility(sender);
            return;
        }

        if (_abilityDefaults is null)
        {
            (ObjectExports exports, ulong[] defaults, _, IReadOnlyDictionary<string, ulong> healingEffects, IReadOnlyDictionary<string, ulong> statusEffects) =
                ClassDefaultExports();
            _abilityKeys = [.. defaults.Concat(healingEffects.Values).Concat(statusEffects.Values).Chunk(AbilityExportsPerBunch)
                .Select(group => sender.Queue(Bunches.Exports(exports, group)))];
            _abilityDefaults = defaults;
            _healingEffectDefaults = healingEffects;
            _statusEffectDefaults = statusEffects;
            return;
        }

        GrantedAbility[] abilities = [.. _abilityDefaults.Select((guid, index) => new GrantedAbility(index + 1, index + 1, guid))];
        _abilityKeys = [sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.AbilityGrants(_player, abilities).Write))];
        _abilityArrayKey = ActivatableAbilities.InitialKey;
        _nextAbilityId = abilities.Length + 1;
        _abilitiesGranted = true;
    }

    // Grants or removes an active gadget's GrantedAbility on the owning character's ability system so the player's own
    // client sees when a gadget such as the Photoelectric Cloak turns on or off.
    private void ServiceGadgetAbility(ReliableSender sender)
    {
        string? abilityPath = _member.Weapons.ActiveGadget?.GrantedAbility;
        if (abilityPath == _gadgetAbility)
        {
            return;
        }

        if (_gadgetAbility is not null && _gadgetAbilityId is { } activeId)
        {
            int nextKey = _abilityArrayKey + 1;
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.AbilityGrantsRemoved(_player, nextKey, _abilityArrayKey, [activeId]).Write));
            _abilityArrayKey = nextKey;
            _gadgetAbility = null;
            _gadgetAbilityId = null;
            return;
        }

        if (abilityPath is null)
        {
            return;
        }

        if (_namedGadgetAbility != abilityPath)
        {
            if (_namedGadgetAbilities.TryGetValue(abilityPath, out ulong cachedGuid))
            {
                _namedGadgetAbility = abilityPath;
                _namedGadgetAbilityGuid = cachedGuid;
            }
            else
            {
                AbilityGrant grant = WorldState.EffectClass(abilityPath);
                IReadOnlyCollection<ObjectExport> existing = _raid.Imports.Exports.Records.Values as IReadOnlyCollection<ObjectExport>
                    ?? [.. _raid.Imports.Exports.Records.Values];
                StaticObjectExport? package = existing.OfType<StaticObjectExport>()
                    .FirstOrDefault(record => record.OuterGuid == 0 && record.Path == grant.Package);
                List<StaticObjectExport> records = [];
                if (package is null)
                {
                    uint packageChecksum = _raid.State.Replication.Catalog.Class(ClassPaths.Package).Checksum;
                    ulong packageGuid = _namedGadgetPackages.TryGetValue(grant.Package, out ulong existingPackageGuid)
                        ? existingPackageGuid
                        : _nextGadgetAbilityGuid;
                    if (packageGuid == _nextGadgetAbilityGuid)
                    {
                        _nextGadgetAbilityGuid += 2;
                        _namedGadgetPackages[grant.Package] = packageGuid;
                    }

                    package = new StaticObjectExport(packageGuid, 0, grant.Package, packageChecksum, false);
                }

                records.Add(package);
                ulong classDefaultGuid = _nextGadgetAbilityGuid;
                _nextGadgetAbilityGuid += 2;
                StaticObjectExport classDefault = new(classDefaultGuid, package.Guid, $"Default__{grant.ClassName}", grant.ExportChecksum, false);
                records.Add(classDefault);
                _gadgetAbilityNaming = sender.Queue(Bunches.Exports(new ObjectExports(records), [classDefault.Guid]));
                _namedGadgetAbility = abilityPath;
                _namedGadgetAbilityGuid = classDefault.Guid;
                _namedGadgetAbilities[abilityPath] = classDefault.Guid;
                return;
            }
        }

        if (_gadgetAbilityNaming is { } pending && sender.Pending(pending))
        {
            return;
        }

        int arrayKey = _abilityArrayKey + 1;
        int id = _nextAbilityId;
        GrantedAbility[] abilities = [new(id, id, _namedGadgetAbilityGuid)];
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.AbilityGrantsAdded(_player, arrayKey, _abilityArrayKey, abilities).Write));
        _abilityArrayKey = arrayKey;
        _nextAbilityId = id + 1;
        _gadgetAbility = abilityPath;
        _gadgetAbilityId = id;
    }

    // The nearest downed player within a defibrillator's reach that is not being knocked out; null when the user is not
    // standing or no such player is in range.
    private RaidPlayer? DefibTarget(HealingItemDefinition item)
    {
        if (_member.Vitals.Status != PlayerStateStatus.Alive || _member.Motion?.Motion.Position is not { } a)
        {
            return null;
        }

        double reach = item.UseDistance + InteractionMovementParameters.DistanceLeeway;
        RaidPlayer? nearest = null;
        double bestDistance = double.PositiveInfinity;
        foreach (RaidPlayer other in _raid.Players)
        {
            if (other.Id == _member.Id || other.Left || other.Departed || other.Vanished
                || other.Vitals is not { IsDbno: true, Knockout: null }
                || other.Motion?.Motion.Position is not { } b)
            {
                continue;
            }

            double distance = Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));
            if (distance > reach || distance >= bestDistance)
            {
                continue;
            }

            bestDistance = distance;
            nearest = other;
        }

        return nearest;
    }

    // The downed player a running defibrillator use is on is held in place. Set on every call: another player's use on the
    // same character may have ended and let go of it.
    private void UpdateDefibTarget()
    {
        if (_member.Weapons.UseState is { BeingUsed: true } use
            && _member.Inventory.Carried.SelectMany(container => container.Items).OfType<ContainerItem>().FirstOrDefault(item => item.Id == use.Item) is { } held
            && _member.Inventory.Items.HealingItems.TryGetValue(held.AssetIndex, out HealingItemDefinition? healing)
            && healing.Kind == HealingEffectKind.Revive
            && DefibTarget(healing) is { } target)
        {
            if (_defibTargetId != target.Id)
            {
                ClearDefibTarget();
                _defibTargetId = target.Id;
            }

            _member.Vitals.SetDefibUsing(true);
            target.Vitals.SetDefibInProgress(true);
            return;
        }

        ClearDefibTarget();
    }

    private void ClearDefibTarget()
    {
        _member.Vitals.SetDefibUsing(false);
        if (_defibTargetId is not { } previous)
        {
            return;
        }

        _defibTargetId = null;
        _raid.Player(previous)?.Vitals.SetDefibInProgress(false);
    }

    // The class defaults of the Raider's abilities, of the spawn-in effect, of the healing items' effects that last
    // and of the downed, dead, electrified, carried load, burning, skill and grabbed effects (both by class path), with the
    // packages they are in.
    private (ObjectExports Exports, ulong[] Abilities, ulong SpawnInEffect, IReadOnlyDictionary<string, ulong> HealingEffects,
        IReadOnlyDictionary<string, ulong> StatusEffects) ClassDefaultExports()
    {
        IReadOnlyCollection<ObjectExport> existing = _raid.Imports.Exports.Records.Values as IReadOnlyCollection<ObjectExport> ?? [.. _raid.Imports.Exports.Records.Values];
        Dictionary<string, StaticObjectExport> packages = existing.OfType<StaticObjectExport>().Where(record => record.OuterGuid == 0)
            .GroupBy(record => record.Path, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        uint packageChecksum = _raid.State.Replication.Catalog.Class(ClassPaths.Package).Checksum;
        List<StaticObjectExport> records = [];
        List<ulong> defaults = [];
        ulong guid = FirstAbilityGuid;
        string[] healing = HealingEffectClasses;
        int abilities = DefaultAbilities.Raider.Count;
        string[] statuses =
        [
            .. DownedEffectClasses, .. ElectrifiedEffectClasses, .. CarriedLoadEffectClasses, .. ShieldSpeedEffectClasses, .. BurningEffectClasses,
            .. ConditionEffectClasses, .. SkillEffectClasses, .. GrabbedEffectClasses, .. BlastStunEffectClasses, .. GassedEffectClasses,
            .. GiantStunEffectClasses, .. SeatedEffectClasses, .. SurgeCoilEffectClasses,
        ];
        foreach (AbilityGrant grant in DefaultAbilities.Raider.Append(SpawnInEffect.ClassDefault).Concat(healing.Concat(statuses).Select(WorldState.EffectClass)))
        {
            if (!packages.TryGetValue(grant.Package, out StaticObjectExport? package))
            {
                package = new StaticObjectExport(guid, 0, grant.Package, packageChecksum, false);
                packages[grant.Package] = package;
                guid += 2;
            }

            records.Add(package);
            StaticObjectExport classDefault = new(guid, package.Guid, $"Default__{grant.ClassName}", grant.ExportChecksum, false);
            guid += 2;
            records.Add(classDefault);
            defaults.Add(classDefault.Guid);
        }

        int statusFirst = abilities + 1 + healing.Length;
        return (new ObjectExports(records), [.. defaults[..abilities]], defaults[abilities],
            healing.Select((path, index) => (path, defaults[abilities + 1 + index])).ToDictionary(StringComparer.Ordinal),
            statuses.Select((path, index) => (path, defaults[statusFirst + index])).ToDictionary(StringComparer.Ordinal));
    }

    /// <inheritdoc />
    void IPlayerChannelsContext.QueueControllerCall(ReliableSender sender, string function, Dictionary<string, object?> parameters, bool reliable)
    {
        ChannelBunch call = Bunches.Actor(ChannelLayout.Controller, _raid.State.Replication.Calls(_raid.State.Objects(_mapped))
            .Call(PlayerClasses.PlayerController.Class, function, parameters, RpcDirection.Client));
        _ = reliable ? sender.Queue(call) : sender.QueueUnreliable(call, UnreliableContent.ControllerCall);
    }

    /// <inheritdoc />
    void IPlayerChannelsContext.ReleaseLoot()
    {
        foreach (ILootingFamily family in _families.Looting)
        {
            family.Release(this);
        }
    }

    /// <inheritdoc />
    (NetObjectReference Instigator, NetObjectReference Causer) IPlayerChannelsContext.HitNames(ReliableSender sender, PlayerHitSource source) =>
        _families.Of<PlayerArcs>().HitNames(this, sender, source);

    internal static string Seconds(double value) => value.ToString("0.000", CultureInfo.InvariantCulture);

    private static string Slot(ItemContainerSlot slot) => $"{slot.Parent.Id}r{slot.Parent.Revision}/{slot.Index}";

    /// <inheritdoc />
    void IPlayerChannelsContext.InventoryChangedAt(uint frame) => _frames.InventoryChangedAt(frame);

    /// <inheritdoc />
    int IPlayerChannelsContext.LevelRevision => _visibleLevelsRevision;

    /// <inheritdoc />
    bool IPlayerChannelsContext.LevelVisible(string level) => _visibleLevels.Contains(level) || level == _raid.GameData.Map.MapPackage;

    /// <inheritdoc />
    IReadOnlyDictionary<string, string> IPlayerChannelsContext.PlacedLevelNames => _placedLevelNames;

    /// <inheritdoc />
    bool IPlayerChannelsContext.MovedSince(uint press) => _input.MovedSince(press);

    /// <inheritdoc />
    MovementInput? IPlayerChannelsContext.Movement(uint frame) => _input.Movement(frame);

    /// <inheritdoc />
    void IPlayerChannelsContext.MapObjects(IEnumerable<ulong> objects) => _mapped.UnionWith(objects);

    /// <inheritdoc />
    bool IPlayerChannelsContext.Mapped(ulong guid) => _mapped.Contains(guid);

    /// <inheritdoc />
    void IPlayerChannelsContext.HoldFrames(double until) => _frames.HoldFrames(until);

    /// <inheritdoc />
    void IPlayerChannelsContext.ExportInteractor(ReliableSender sender) => _frames.ExportInteractor(this, sender);

    /// <inheritdoc />
    void IPlayerChannelsContext.RunInteraction(PawnInteraction interaction) => _frames.RunInteraction(interaction);

    /// <inheritdoc />
    void IPlayerChannelsContext.SucceedInteraction() => _frames.SucceedInteraction();

    /// <inheritdoc />
    uint IPlayerChannelsContext.NextInteractionSequence() => _frames.NextInteractionSequence();

    /// <inheritdoc />
    void IPlayerChannelsContext.ShowInteraction(PawnInteraction interaction, double? succeedsAt, InteractNodeSource? node) =>
        _frames.ShowInteraction(interaction, succeedsAt, node);

    /// <inheritdoc />
    void IPlayerChannelsContext.ShownInteractionEvent(LastInteractionEvent @event) => _frames.ShownInteractionEvent(@event);

    /// <inheritdoc />
    bool IPlayerChannelsContext.HasInteraction(ulong interaction) => _families.Usable.Any(family => family.ShowsOthersUsing(this, interaction));

    /// <inheritdoc />
    void IPlayerChannelsContext.ExtendFrameHold(double until) => _frames.ExtendFrameHold(until);

    /// <inheritdoc />
    void IPlayerChannelsContext.Climb(uint frame, int ladder, bool topEntry) => _frames.Movement?.Climb(frame, ladder, topEntry);

    void IPlayerChannelsContext.RideZipline(uint frame, ZiplineLine line) => _frames.Movement?.Ride(frame, line);

    /// <inheritdoc />
    bool IPlayerChannelsContext.FocusUsable(ulong target) => LifeAllows(target) && !HandsTooFull(target) && _families.Usable.Any(family => family.Usable(this, target))
        && !(target == _outOfReach && InputFrame is { } newest && OutOfReach(target, newest) is not null);

    /// <inheritdoc />
    bool IPlayerChannelsContext.InteractionRunning => _families.Timed.Any(family => family.HoldsFrames(this));

    /// <inheritdoc />
    void IPlayerChannelsContext.LogUnhandled(InteractionRequest request)
    {
        if (!_families.Usable.Any(family => family.Knows(this, request.Target)))
        {
            _unknownRequests.Add($"0x{request.Target:x} {request.Request}@{request.Frame}");
        }
    }

    private WorldActor Actor(ulong guid) => _raid.State.Actor(guid);

    private int ChannelOf(ulong actor) => Array.Find(_bindings, binding => binding.Guid == actor).Channel;
}
