using Ares.Raid.Transport;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The replication ids of the downed effects the character's own client has in its active effects.</summary>
/// <param name="Bleed">The bleed, or null.</param>
/// <param name="MovementBleed">The movement bleed (while crawling), or null.</param>
/// <param name="Status">The downed status, or null.</param>
/// <param name="Dead">The dead effect, or null.</param>
internal readonly record struct DownedEffectIds(int? Bleed, int? MovementBleed, int? Status, int? Dead)
{
    /// <summary>The ids present.</summary>
    public int[] All => [.. ((int?[])[Bleed, MovementBleed, Status, Dead]).OfType<int>()];
}

/// <summary>
/// The character's life state for its own client, as the game shows a raider going down, bleeding out, dying and being
/// revived: the life state on the character and the player state, the downed effects in the active effects, the
/// knockout, revive and loot interactions, the interactor while the character goes down, and its crouched capsule. The
/// character's simulation reads the life state from the vitals; while the character is downed its crawling runs the
/// movement bleed.
/// </summary>
public sealed partial class PlayerChannels
{
    // The vitals' life state change and immobilization flag the character's simulation was given last.
    private int _vitalsFed;
    private bool _immobilizedFed;

    // What the client was shown: the player state's life state, the downed effects, the knockout, revive and loot interactions' states, whether the
    // interactor's interactions are off, and whether the character lies on its crouched capsule.
    private PlayerStateStatus _stateStatusShown;
    private DownedEffectIds _downedEffects;
    private DownedInteractionStates _downedInteractionsShown = DownedInteractionStates.Disabled;
    private bool _reviveHoldShown;
    private bool _interactionsOff;
    private bool _crouchShown;
    private int[]? _heldShown;
    private int[]? _gettingUpShown;

    // The exports naming the knockout, revive and loot interactions, and whether the client has them.
    private ReliableKey? _downedNaming;
    private bool _downedNamed;

    // The class defaults of the downed effects and of an electric shock's, by class path, exported with the abilities.
    private IReadOnlyDictionary<string, ulong> _statusEffectDefaults = new Dictionary<string, ulong>();

    /// <summary>The character's life state as its client was last shown it.</summary>
    public PlayerStateStatus LifeShown { get; private set; }

    // The classes of the effects of a raider going down and dying: the bleed, the movement bleed, the downed status,
    // the dead effect, the one that holds a downed raider in place and the one of a revived raider getting up.
    private string[] DownedEffectClasses
    {
        get
        {
            PlayerDownedDefinition downed = _raid.GameData.Data.PlayerDowned;
            return [downed.BleedEffect.EffectClass, downed.MovementBleedEffect.EffectClass, downed.StatusEffect.EffectClass, GameNames.DownedEffects.Dead,
                ImmobilizedEffect.Definition.EffectClass, GettingUpEffect.Definition.EffectClass];
        }
    }

    // Gives the character's simulation the vitals' life state when it changed (from its next tick on, or from a given tick:
    // a fatal fall's landing), with whether a fall caused it and whether a knockout or a defibrillator holds it in place.
    private void FeedVitals(uint? from = null)
    {
        PlayerVitals vitals = _member.Vitals;
        bool immobilized = vitals.HeldInPlace;
        if (_frames.Movement is not { } movement || (vitals.StatusVersion == _vitalsFed && immobilized == _immobilizedFed))
        {
            return;
        }

        VitalStatus status = vitals.Status switch
        {
            PlayerStateStatus.Dbno => VitalStatus.Downed,
            PlayerStateStatus.Dead => VitalStatus.Dead,
            _ => VitalStatus.Alive,
        };
        movement.SetVitals(from ?? movement.Frame + 1, new VitalInput(status, vitals.LatestDamage, vitals.StatusVersion == _fallStatusVersion, immobilized));
        _vitalsFed = vitals.StatusVersion;
        _immobilizedFed = immobilized;
    }

    // A downed character crawls while its downed node moves it.
    private void FeedCrawling()
    {
        if (_member.Vitals.IsDbno && _frames.Movement is { } movement)
        {
            _member.Vitals.SetCrawling(Crawling(movement.Latest));
        }
    }

    /// <summary>Whether a simulated character crawls: it is in the downed node and the node moves it.</summary>
    /// <param name="state">The character's state.</param>
    /// <returns>True while it crawls.</returns>
    public static bool Crawling(CharacterState state) =>
        state.Downed is { Stage: DownedStage.Downed, Exited: false } down && ((down.NodeVelocity.X * down.NodeVelocity.X) + (down.NodeVelocity.Y * down.NodeVelocity.Y)) > 0;

    // Whether the downed character's hold while it goes down is over: its downed node has taken over and no longer holds
    // it. Without a simulation the hold counts as over.
    private bool DownedHoldOver() =>
        _frames.Movement is not { } movement
        || movement.Latest.Downed is { Stage: DownedStage.Downed, Node: { Ticks: > 0, GoingDownTag: false } };

    /// <summary>
    /// Shows the client its character's life state as it changed, in the order the game sends a downing: the end of the
    /// interaction the character ran (<see cref="EndInteractions"/>), the character's life state, the downed effects (bleed and downed status; the movement bleed while crawling; the dead effect), the
    /// player state's life state, then the knockout and revive interactions (usable on a downed character, with the revive's
    /// hold time) or, on death, the loot interaction, the interactor (off while the character goes down) and the crouched
    /// capsule. The health attributes and the downing hit go with the vitals. The character's defeat and the end of the
    /// player's round follow its death (<see cref="PlayerDeparture"/>).
    /// </summary>
    private void ServiceDowned(ReliableSender sender, double now)
    {
        if (!_abilitiesGranted)
        {
            return;
        }

        PlayerVitals vitals = _member.Vitals;
        PlayerStateStatus status = vitals.Status;
        double world = _raid.WorldSeconds(now);
        if (status == PlayerStateStatus.Alive && LifeShown == PlayerStateStatus.Alive && !_interactionsOff && !_crouchShown && _downedEffects.All.Length == 0
            && _downedInteractionsShown == DownedInteractionStates.Disabled && _heldShown is null && _gettingUpShown is null && !vitals.IsGettingUp(world)
            && !vitals.HeldInPlace)
        {
            return;
        }

        if (status != LifeShown)
        {
            EndInteractions(sender, status);
            ShowLifeState(sender, status, world);
        }

        ShowHold(sender, ref _heldShown, ImmobilizedEffect.Definition, vitals.HeldInPlace, world);
        ShowHold(sender, ref _gettingUpShown, GettingUpEffect.Definition, vitals.IsGettingUp(world), vitals.GotUpAt);
        ShowMovementBleed(sender, status == PlayerStateStatus.Dbno && vitals.Crawling, world);
        ShowDownedInteractions(sender);
        ShowInteractor(sender, status);
        bool crouched = _frames.Movement?.Latest.Downed is { Exited: false, Crouched: true };
        if (crouched == _crouchShown)
        {
            return;
        }

        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.CrouchedContent(crouched)));
        _crouchShown = crouched;
    }

    // Gives the client an effect that holds its character, from the time it started, and takes it off after: the one that
    // stops a downed character's crawling while a knockout or a defibrillator is used on it, and the one of a revived
    // character until it is up.
    private void ShowHold(ReliableSender sender, ref int[]? shown, GameplayEffectDefinition effect, bool held, double startedAt)
    {
        if (held == (shown is not null))
        {
            return;
        }

        if (shown is { } ended)
        {
            _effects.Remove(sender, ended);
            shown = null;
            return;
        }

        (shown, _) = _effects.Add(sender, [Effect(effect)], startedAt);
    }

    // Going down, and dying, end the interaction the character runs, first thing: what it was using ends (each family says
    // how, and what a downed character goes on with), and the client is told its interactor's interaction ended
    // unsuccessfully, unless something goes on.
    // Ladders, zip lines and the Snap Hook end with the character's simulation, which leaves them for the death node.
    private void EndInteractions(ReliableSender sender, PlayerStateStatus status)
    {
        if (status == PlayerStateStatus.Alive)
        {
            return;
        }

        if (InterruptInteractions(sender, status == PlayerStateStatus.Dead ? Interruption.Died : Interruption.Downed, _raid.Clock()))
        {
            return;
        }

        _frames.ExportInteractor(this, sender);
        if (_frames.InteractorExported)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn,
                _raid.State.InteractorCall(_player, FunctionNames.ClientEndInteractionUnsuccessfullyImplementation).Write));
        }
    }

    // Ends what the character is using, as far as the game does not let it go on. Returns whether something goes on.
    private bool InterruptInteractions(ReliableSender sender, Interruption cause, double now)
    {
        InterruptionOutcome[] outcomes = [.. _families.Timed.Select(family => family.Interrupt(this, sender, cause, now))];
        if (outcomes.Contains(InterruptionOutcome.Failed))
        {
            _frames.FailInteraction();
        }

        return outcomes.Contains(InterruptionOutcome.GoesOn);
    }

    // The character's and the player state's life state with the downed effects it adds or removes.
    private void ShowLifeState(ReliableSender sender, PlayerStateStatus status, double world)
    {
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.PawnStatusContent(status)));
        PlayerDownedDefinition downed = _raid.GameData.Data.PlayerDowned;
        List<(SelfEffect Effect, Action<int> Shown)> added = [];
        List<int> removed = [];
        if (LifeShown == PlayerStateStatus.Alive && status != PlayerStateStatus.Alive)
        {
            added.Add((Effect(downed.BleedEffect), id => _downedEffects = _downedEffects with { Bleed = id }));
            added.Add((Effect(downed.StatusEffect), id => _downedEffects = _downedEffects with { Status = id }));
        }

        switch (status)
        {
            case PlayerStateStatus.Dead:
                removed.AddRange(((int?[])[_downedEffects.MovementBleed]).OfType<int>());
                _downedEffects = _downedEffects with { MovementBleed = null };
                added.Add((new SelfEffect(_statusEffectDefaults[GameNames.DownedEffects.Dead], ActiveGameplayEffects.InfiniteDuration, 0),
                    id => _downedEffects = _downedEffects with { Dead = id }));
                break;
            case PlayerStateStatus.Alive:
                removed.AddRange(_downedEffects.All);
                _downedEffects = default;
                break;
        }

        _effects.Remove(sender, removed);
        if (added.Count > 0)
        {
            int[] ids = _effects.Add(sender, [.. added.Select(entry => entry.Effect)], world).Ids;
            for (int index = 0; index < ids.Length; index++)
            {
                added[index].Shown(ids[index]);
            }
        }

        // The player state shows the downed and revived states; a dead player's defeat there belongs to the death exit.
        PlayerStateStatus state = status == PlayerStateStatus.Alive ? PlayerStateStatus.Alive : PlayerStateStatus.Dbno;
        if (state != _stateStatusShown)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.PlayerState, _raid.State.PlayerStateStatusContent(state)));
            _stateStatusShown = state;
        }

        LifeShown = status;
        if (status == PlayerStateStatus.Dead)
        {
            _raid.LifeLog.Add(_member.Id, PlayerLifeLog.DeathShown, world);
        }
    }

    // Adds the movement bleed while the downed character crawls and removes it when it stops.
    private void ShowMovementBleed(ReliableSender sender, bool crawling, double world)
    {
        switch (crawling)
        {
            case true when _downedEffects.MovementBleed is null:
                _downedEffects = _downedEffects with { MovementBleed = _effects.Add(sender, Effect(_raid.GameData.Data.PlayerDowned.MovementBleedEffect), world) };
                break;
            case false when _downedEffects.MovementBleed is { } id:
                _effects.Remove(sender, id);
                _downedEffects = _downedEffects with { MovementBleed = null };
                break;
        }
    }

    // The knockout and revive interactions are usable on a downed character (the knockout ongoing while another player
    // holds it); on a dead one they are off and the loot interaction is usable. The client is given their names first.
    private void ShowDownedInteractions(ReliableSender sender)
    {
        DownedInteractionStates wanted = DownedInteractionStates.Of(_member.Vitals);
        if (wanted == _downedInteractionsShown || !DownedInteractionsNamed(sender))
        {
            return;
        }

        DownedInteractions interactions = _raid.State.DownedInteractionsOf(_player);
        DownedInteractionStates shown = _downedInteractionsShown;
        if (wanted.Knockout != shown.Knockout || wanted.Revive != shown.Revive)
        {
            double? hold = !_reviveHoldShown && wanted.Revive == CurrentInteractionState.Idle && wanted.Revive != shown.Revive ? _member.Vitals.ReviveSeconds : null;
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, writer =>
            {
                if (wanted.Knockout != shown.Knockout)
                {
                    _raid.State.DownedInteractionContent(interactions.Knockout, false, wanted.Knockout).Write(writer);
                }

                if (wanted.Revive != shown.Revive)
                {
                    _raid.State.DownedInteractionContent(interactions.Revive, false, wanted.Revive, hold).Write(writer);
                }
            }));
            _reviveHoldShown |= hold is not null;
        }

        if (wanted.Loot != _downedInteractionsShown.Loot)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.DownedInteractionContent(interactions.Loot, true, wanted.Loot).Write));
        }

        _downedInteractionsShown = wanted;
    }

    // Whether the client has the knockout, revive and loot interactions named; names them once.
    private bool DownedInteractionsNamed(ReliableSender sender)
    {
        if (_downedNamed)
        {
            return true;
        }

        if (_downedNaming is not { } naming)
        {
            (ObjectExports exports, ulong[] roots) = _raid.State.DownedInteractionExports(_player);
            _downedNaming = sender.Queue(Bunches.Exports(exports, roots));
            return false;
        }

        _downedNamed = !sender.Pending(naming);
        return _downedNamed;
    }

    // The interactor's interactions are off from the downing until the hold while the character goes down is over.
    private void ShowInteractor(ReliableSender sender, PlayerStateStatus status)
    {
        bool off = status switch
        {
            PlayerStateStatus.Dbno => !DownedHoldOver(),
            PlayerStateStatus.Dead => _interactionsOff,
            _ => false,
        };
        if (off == _interactionsOff)
        {
            return;
        }

        _frames.ExportInteractor(this, sender);
        if (!_frames.InteractorExported)
        {
            return;
        }

        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.InteractionsEnabledContent(_player, !off).Write));
        _interactionsOff = off;
    }

    // An effect the character applies to itself as the game data defines it.
    private SelfEffect Effect(GameplayEffectDefinition effect) =>
        new(_statusEffectDefaults[effect.EffectClass], effect is { DurationPolicy: GameplayEffectDurationPolicy.HasDuration, Duration: { } duration }
            ? (float)duration
            : ActiveGameplayEffects.InfiniteDuration, (float)effect.Period);
}
