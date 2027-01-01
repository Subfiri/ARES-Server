using Ares.Common.Game.Identity;
using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The other players of the raid as one player sees them: each one's player state and character on their own pair of
/// channels, then the character's movement as it changes. A squadmate's player state opens as soon as they join, with
/// their squad and slot. A player who leaves with an elevator, or leaves the raid before their character spawned, is
/// removed; a character that died or whose player left without extracting stays as a body until its lifetime ends.
/// </summary>
internal sealed class PlayerObserved : IPlayerFamily
{
    // Other players' movement is sent at most this often.
    private const double ObservedFrameInterval = 0.05;

    // Other players' stamina is sent at most this often.
    private const double ObservedStaminaInterval = 0.5;
    private const int MaxObservedFramesInFlight = 32;

    // Most hit reactions in one bunch, which keeps them well inside a packet.
    private const int ReactionsPerBunch = 16;

    // Static object export guids for gadget abilities shown on observed characters.
    private const ulong FirstObservedGadgetAbilityGuid = 0x180001;

    private Dictionary<long, ObservedPlayer> _observed = [];

    // Characters opened so far, which numbers each opening.
    private int _openings;

    private enum ObservedStage
    {
        Hidden,
        StateOpening,

        // The player vanished: their player state stays open, their character's channel is closed.
        Vanished,
        PawnOpening,
        Linking,
        Visible,
        Gone,
    }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerObserved copy = (PlayerObserved)MemberwiseClone();
        copy._observed = new Dictionary<long, ObservedPlayer>(_observed);
        return copy;
    }

    /// <summary>Which opening of a player's character this client has: a character that was closed and opened again has another number.</summary>
    /// <param name="player">User id.</param>
    /// <returns>The number, or null while the client does not have the character.</returns>
    public int? CharacterOpening(long player) => _observed.TryGetValue(player, out ObservedPlayer observed) && observed.Stage == ObservedStage.Visible ? observed.Opening : null;

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        RaidWorld raid = player.Raid;
        if (raid.Channels.ObservedPlayer(channel) is not { } observed || observed >= raid.Players.Count)
        {
            return false;
        }

        _observed[raid.Players[observed].Id] = new ObservedPlayer(ObservedStage.Gone);
        return true;
    }

    // Shows the client the other players of the raid once their characters move (a squadmate's player state as soon as
    // they join): opens each one's player state as a simulated actor, then its character at its latest movement, links them and gives the character its
    // appearance; then sends that character's movement as it changes, unreliably, each frame coded
    // against the newest frame the client confirmed, and its skin selection when the player's look changes. A player who leaves with an elevator is
    // removed, as is a body whose lifetime ended. A player who vanishes loses their character (closed as out of relevance, so it can open again when they
    // show again); their player state stays.
    // Everyone is shown everywhere; far-away players are not filtered out yet.
    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        IReadOnlyList<RaidPlayer> players = raid.Players;
        for (int index = 0; index < players.Count; index++)
        {
            RaidPlayer member = players[index];
            ObservedPlayer observed = _observed.GetValueOrDefault(member.Id, new ObservedPlayer(ObservedStage.Hidden));
            if (member.Id == player.Member.Id || observed.Stage == ObservedStage.Gone || observed.Keys.Any(sender.Pending)
                || raid.State.FindPlayer(member.Id) is not { } other)
            {
                continue;
            }

            int stateChannel = raid.Channels.ObservedState(index);
            int pawnChannel = stateChannel + 1;
            if (member is { Departed: true } or { Left: true, LeavesBody: false } || (member.Body is { } body && !body.Present(raid.WorldSeconds(now))))
            {
                if (observed.Stage >= ObservedStage.PawnOpening)
                {
                    sender.Queue(Bunches.Close(pawnChannel, Bunches.Destroyed));
                }

                if (observed.Stage >= ObservedStage.StateOpening)
                {
                    sender.Queue(Bunches.Close(stateChannel, Bunches.Destroyed));
                }

                _observed[member.Id] = new ObservedPlayer(ObservedStage.Gone);
                continue;
            }

            // The client has the player state once its opening arrived.
            if (observed.Stage >= ObservedStage.StateOpening)
            {
                player.MapObjects([other.PlayerState]);
            }

            if (member.Vanished)
            {
                _observed[member.Id] = observed.Stage switch
                {
                    ObservedStage.Hidden or ObservedStage.Vanished => observed,
                    ObservedStage.StateOpening => observed with { Stage = ObservedStage.Vanished },
                    _ => new ObservedPlayer(ObservedStage.Vanished) { Keys = [sender.Queue(Bunches.Close(pawnChannel, Bunches.Relevancy))] },
                };
                continue;
            }

            // A squadmate's player state names the squad, which the client has once its own squad member was created.
            bool squadmate = other.Squad == player.Player.Squad;
            if (member.Motion is not { } motion || (squadmate && player.Phase < DeliveryPhase.SquadMemberPending))
            {
                if (squadmate && observed.Stage == ObservedStage.Hidden && player.Phase >= DeliveryPhase.SquadMemberPending)
                {
                    _observed[member.Id] = OpenObservedState(raid, sender, other, stateChannel, squadmate);
                }

                continue;
            }

            // The character of a player who connected again counts its ticks anew: this client drops what it has of the last one
            // and gets the character opened again.
            if (observed.Stage >= ObservedStage.PawnOpening && observed.Client != motion.Client)
            {
                _observed[member.Id] = new ObservedPlayer(ObservedStage.Vanished) { Keys = [sender.Queue(Bunches.Close(pawnChannel, Bunches.Relevancy))] };
                continue;
            }

            PlayerAppearance? look = member.Appearance;
            if (observed.Stage == ObservedStage.Visible)
            {
                observed = ShowShield(player, sender, other, member.Vitals, pawnChannel, observed);
                observed = ShowHits(player, sender, other, member.Hits, pawnChannel, observed);
                observed = ShowEmote(player, sender, other, member, pawnChannel, observed);
                observed = ShowFieldWork(raid, sender, other, member.FieldWork, pawnChannel, observed);
                observed = ShowHealingCloud(raid, sender, member.RevivalCloud, pawnChannel, observed);
                observed = ShowGadgetAbility(raid, sender, other, member.Weapons.ActiveGadget?.GrantedAbility, pawnChannel, observed);
                observed = observed with { Life = ObservedLife.Show(raid, sender, other, member, pawnChannel, observed.Life, raid.WorldSeconds(now)) };
                observed = observed with { Hands = observed.Hands.Show(raid, sender, other, member.Id, pawnChannel) };
                observed = ShowCrouched(raid, sender, motion, pawnChannel, observed);
                observed = observed with { Stamina = observed.Stamina.Send(raid.State, sender, other, pawnChannel, StaminaOf(motion), now, ObservedStaminaInterval) };
                if (observed.InFlight.Length != 0)
                {
                    observed = Confirmed(sender, observed);
                }
            }

            _observed[member.Id] = observed.Stage switch
            {
                ObservedStage.Hidden => OpenObservedState(raid, sender, other, stateChannel, squadmate),
                ObservedStage.StateOpening or ObservedStage.Vanished => OpenObservedPawn(player, sender, other, member, pawnChannel, motion, now) with { Opening = ++_openings },
                ObservedStage.PawnOpening => LinkObservedPawn(player, sender, other, stateChannel, observed),
                ObservedStage.Linking => ShowObservedPawn(raid, sender, other, member, pawnChannel, observed, motion, look),
                ObservedStage.Visible when !PlayerAppearance.SameLook(look, observed.Look) => SendLook(raid, sender, other, pawnChannel, observed, look),
                _ when (motion.Tick > observed.SentTick || (motion.Tick > observed.Tick && observed.InFlight.Length == 0))
                    && now - observed.SentAt >= ObservedFrameInterval =>
                    SendObservedFrame(player, sender, member, pawnChannel, observed, motion, now),
                _ => observed,
            };
        }
    }

    private static ObservedPlayer OpenObservedState(RaidWorld raid, ReliableSender sender, WorldPlayer other, int channel, bool squadmate)
    {
        ActorSpawn spawn = new(other.PlayerState, raid.Imports.Archetypes[raid.State.Actor(other.PlayerState).ClassPath], 0, default);
        ActorInitialization open = new(spawn, null, [raid.State.ObservedPlayerStateProperties(other, squadmate)]);
        return new ObservedPlayer(ObservedStage.StateOpening) { Keys = [sender.Queue(open.ToBunch(channel, sender.NextSequence(channel), []))] };
    }

    // The character opens as a simulated proxy with its movement's first (reset) frame.
    // Other players' frames carry only the fields the game sends to other clients (PendulumCodec.Others).
    // Frames are numbered by the character's simulation tick (about 30 per second).
    private static ObservedPlayer OpenObservedPawn(IPlayerChannelsContext player, ReliableSender sender, WorldPlayer other, RaidPlayer member, int channel,
        PlayerMotion motion, double now)
    {
        RaidWorld raid = player.Raid;
        IReadOnlyDictionary<int, PendulumSlot> state = ObservedState(player, member, motion);
        Rotator facing = new(0, (motion.Motion.Yaw ?? 0) * 180 / Math.PI, 0);
        ActorSpawn spawn = new(other.Pawn, raid.Imports.Archetypes[raid.State.Actor(other.Pawn).ClassPath], 0, motion.Motion.Position, facing);
        ushort pitch = WorldState.CompressedPitch(motion.Pitch);
        ActorInitialization open = new(spawn, null,
            [WorldState.Merge(raid.State.ObservedPawnProperties(other, pitch), raid.State.BlackboardFrame(0, motion.Tick, state, new Dictionary<int, PendulumSlot>(), PendulumCodec.Others))]);
        return new ObservedPlayer(ObservedStage.PawnOpening, motion.Tick, state, now, pitch, motion.Tick)
        {
            Client = motion.Client,
            Keys = [sender.Queue(open.ToBunch(channel, sender.NextSequence(channel), []))],
        };
    }

    // The character's appearance, emote, crafting and carrying components, ability system and knockout, revive, loot and grab removal
    // interactions are named with the links; the emotes' animation sequences once per client.
    private static ObservedPlayer LinkObservedPawn(IPlayerChannelsContext player, ReliableSender sender, WorldPlayer other, int stateChannel, ObservedPlayer observed)
    {
        RaidWorld raid = player.Raid;
        WorldState state = raid.State;
        player.MapObjects([other.PlayerState, other.Pawn]);
        (ObjectExports appearanceExports, ulong appearance) = state.AppearanceExports(other);
        (ObjectExports emoteExports, ulong emote) = state.EmoteExports(other);
        (ObjectExports craftingExports, ulong crafting) = state.FieldCraftingExports(other);
        (ObjectExports abilityExports, ulong abilitySystem) = WorldState.AbilityExports(other);
        (ObjectExports interactionExports, ulong[] interactions) = state.DownedInteractionExports(other);
        (ObjectExports courierExports, ulong courier) = state.CourierExports(other);
        (ObjectExports grabRemovalExports, ulong grabRemoval) = state.GrabRemovalExports(other);
        ObjectExports exports = new([.. ((ObjectExports[])[appearanceExports, emoteExports, craftingExports, abilityExports, interactionExports, courierExports, grabRemovalExports])
            .SelectMany(group => group.Records.Values).DistinctBy(record => record.Guid)]);
        return observed with
        {
            Stage = ObservedStage.Linking,
            Keys =
            [
                sender.Queue(Bunches.Actor(stateChannel, state.ObservedPawnLinks(other))),
                sender.Queue(Bunches.Exports(exports, [appearance, emote, crafting, abilitySystem, courier, .. interactions, grabRemoval])),
                .. player.ExportEmoteAnimations(sender),
            ],
        };
    }

    // The linked character gets its appearance, its attribute set, created with its health, weight and stamina values as every
    // client has them, and how long its revive is held: without that a squadmate's client takes the revive for a press.
    private static ObservedPlayer ShowObservedPawn(RaidWorld raid, ReliableSender sender, WorldPlayer other, RaidPlayer member, int channel, ObservedPlayer observed,
        PlayerMotion motion, PlayerAppearance? look)
    {
        HealthAttributes health = HealthAttributes.Of(member.Vitals);
        WeightAttributes? weight = ObservedLife.WeightOf(member);
        StaminaAttributes stamina = StaminaOf(motion);
        return observed with
        {
            Stage = ObservedStage.Visible,
            Look = look,
            HitCursor = member.Hits.End,
            // What the character crafted, salvaged and repaired before it showed up is not played again.
            FieldWork = member.FieldWork with { Crafting = false },
            HealingCloudSequence = member.RevivalCloud?.EffectSequence ?? 0,
            Life = ObservedLife.Opened(health, weight),
            Hands = ShownHands.Opened(raid.Carryables.Hands(member.Id)),
            Stamina = new ShownStamina(stamina),
            Keys =
            [
                sender.Queue(Bunches.Actor(channel, raid.State.AppearanceContent(other, look).Write)),
                sender.Queue(Bunches.Actor(channel, raid.State.ObservedAttributeSetCreation(other, health, weight, stamina).Write)),
                .. raid.State.RoundComponentCreation(other).Select(component => sender.Queue(Bunches.Actor(channel, component.Write))),
                sender.Queue(Bunches.Actor(channel, raid.State.DownedInteractionContent(raid.State.DownedInteractionsOf(other).Revive, false,
                    DownedInteractionStates.Disabled.Revive, member.Vitals.ReviveSeconds).Write)),
            ],
        };
    }

    // The stamina of the character as it moved last.
    private static StaminaAttributes StaminaOf(PlayerMotion motion) =>
        motion.Motion.Character is { } character ? StaminaAttributes.Of(character.Stamina) : StaminaAttributes.Default;

    // A downed character lies on its crouched capsule (bIsCrouched) once its downed node holds it, until it stands up.
    private static ObservedPlayer ShowCrouched(RaidWorld raid, ReliableSender sender, PlayerMotion motion, int channel, ObservedPlayer observed)
    {
        bool crouched = motion.Motion.Character?.Downed is { Exited: false, Crouched: true };
        if (crouched == observed.Crouched)
        {
            return observed;
        }

        sender.Queue(Bunches.Actor(channel, raid.State.CrouchedContent(crouched)));
        return observed with { Crouched = crouched };
    }

    // Replicates the observed player's shield health and capacity on their character's health component so other players
    // (such as shooters) see active shields and shield changes.
    private static ObservedPlayer ShowShield(IPlayerChannelsContext player, ReliableSender sender, WorldPlayer other, PlayerVitals vitals, int channel,
        ObservedPlayer observed)
    {
        ShieldVitals shield = vitals.Shield;
        if (observed.ShieldSent ? shield == observed.Shield : shield is { Health: 0, MaxHealth: 0 })
        {
            return observed;
        }

        if (observed.HealthNaming is not { } naming)
        {
            return observed with { HealthNaming = sender.Queue(Bunches.Exports(player.Raid.State.InventoryExports(other), [other.Health])) };
        }

        if (sender.Pending(naming))
        {
            return observed;
        }

        StableSubobjectContent? content = observed.ShieldSent
            ? player.Raid.State.ShieldChangeContent(other, observed.Shield, shield)
            : player.Raid.State.ShieldContent(other, vitals);
        if (content is not null)
        {
            sender.Queue(Bunches.Actor(channel, content.Write));
        }

        return observed with { Shield = shield, ShieldSent = true };
    }

    // The hit reactions (and shield break) of the hits the observed player took since the last ones shown, reliable on the
    // character's health component; the component is named to this client first, once per opening of the character.
    private static ObservedPlayer ShowHits(IPlayerChannelsContext player, ReliableSender sender, WorldPlayer other, PlayerHitLog hits, int channel,
        ObservedPlayer observed)
    {
        if (observed.HitCursor >= hits.End)
        {
            return observed;
        }

        if (observed.HealthNaming is not { } naming)
        {
            return observed with { HealthNaming = sender.Queue(Bunches.Exports(player.Raid.State.InventoryExports(other), [other.Health])) };
        }

        if (sender.Pending(naming))
        {
            return observed;
        }

        IReadOnlyList<PlayerHitReport> taken = hits.Since(observed.HitCursor);
        ActorFieldPayload[] reactions = [.. taken.Select(hit => PlayerHitMessages.HitReact(hit, player.HitNames(sender, hit.Source).Causer).ToPayload())];
        foreach (ActorFieldPayload[] batch in reactions.Chunk(ReactionsPerBunch))
        {
            sender.Queue(Bunches.Actor(channel, new StableSubobjectContent(other.Health, HealthComponentCalls.Block(batch)).Write));
        }

        ShowShieldBreak(player, sender, other, taken, channel);
        return observed with { HitCursor = hits.End };
    }

    // The break of the observed player's shield, when one of the hits broke it.
    private static void ShowShieldBreak(IPlayerChannelsContext player, ReliableSender sender, WorldPlayer other, IReadOnlyList<PlayerHitReport> taken, int channel)
    {
        if (taken.LastOrDefault(hit => hit.Outcome.ShieldBroke) is not { } broke)
        {
            return;
        }

        NetObjectReference instigator = broke.Source.Instigator != 0 && player.Mapped(broke.Source.Instigator)
            ? new NetObjectReference(broke.Source.Instigator)
            : player.HitNames(sender, broke.Source).Instigator;
        sender.Queue(Bunches.Actor(channel, new StableSubobjectContent(other.Health, HealthComponentCalls.Block([new ArmorBreakCall(instigator).ToPayload()])).Write));
    }

    // The observed player's emote once it changed: a new activation sends the emote component's update (animation and
    // dialogue data), and the emote ability's tag is added to the character's tag counts when an emote starts playing and
    // removed when none plays any more. The character's channel delivers them in order with its other content. The
    // animation sequences of the emotes in the player's list are named ahead, so that an emote rarely waits for its own.
    private static ObservedPlayer ShowEmote(IPlayerChannelsContext player, ReliableSender sender, WorldPlayer other, RaidPlayer member, int channel, ObservedPlayer observed)
    {
        IReadOnlyList<EmoteDefinition> emotes = member.Emotes;
        if (!ReferenceEquals(emotes, observed.NamedEmotes) && player.NameEmotes(sender, emotes))
        {
            observed = observed with { NamedEmotes = emotes };
        }

        PlayerEmote? emote = member.Emote;
        if (emote is null || emote == observed.Emote || !player.NameEmotes(sender, [emote.Emote]))
        {
            return observed;
        }

        RaidWorld raid = player.Raid;
        List<StableSubobjectContent> blocks = [];
        if (emote.Activation != observed.Emote?.Activation)
        {
            blocks.Add(raid.State.EmoteContent(other, emote));
        }

        bool tagged = observed.Emote?.Active ?? false;
        if (emote.Active != tagged)
        {
            blocks.Add(raid.State.EmoteTagChange(other, raid.GameData.Data.Names.AbilityEmoteTag, emote.Active));
        }

        if (blocks.Count != 0)
        {
            sender.Queue(Bunches.Actor(channel, writer => blocks.ForEach(block => block.Write(writer))));
        }

        return observed with { Emote = emote };
    }

    // The observed player's crafting, salvaging and repairs once they changed: the crafting state with the tag the crafting
    // animation needs, the success of a craft and the sounds of the others.
    private static ObservedPlayer ShowFieldWork(RaidWorld raid, ReliableSender sender, WorldPlayer other, FieldWorkState state, int channel, ObservedPlayer observed)
    {
        if (state == observed.FieldWork)
        {
            return observed;
        }

        sender.Queue(Bunches.Actor(channel, raid.State.FieldWorkChange(other, observed.FieldWork, state, raid.GameData.FieldWork.CraftingTag)));
        return observed with { FieldWork = state };
    }

    // Plays Cloud of Renewal's healing cloud effect on this observed pawn whenever its owner triggers a new cloud.
    private static ObservedPlayer ShowHealingCloud(RaidWorld raid, ReliableSender sender, RevivalHealingCloud? cloud, int channel, ObservedPlayer observed)
    {
        if (cloud is null || cloud.EffectSequence == observed.HealingCloudSequence)
        {
            return observed;
        }

        sender.Queue(Bunches.Actor(channel, raid.State.HealingCloudEffectCall(cloud.LastEffectDuration).Write));
        return observed with { HealingCloudSequence = cloud.EffectSequence };
    }

    // Grants or clears an active gadget's GrantedAbility on the observed character's ability system so other players see
    // when a gadget such as the Photoelectric Cloak is turned on or off.
    private static ObservedPlayer ShowGadgetAbility(RaidWorld raid, ReliableSender sender, WorldPlayer other, string? abilityPath, int channel, ObservedPlayer observed)
    {
        if (abilityPath == observed.GadgetAbility)
        {
            return observed;
        }

        if (observed.GadgetAbility is not null && observed.GadgetAbilityId is { } activeId)
        {
            int nextKey = observed.GadgetAbilityKey + 1;
            sender.Queue(Bunches.Actor(channel, raid.State.AbilityGrantsRemoved(other, nextKey, observed.GadgetAbilityKey, [activeId]).Write));
            return observed with { GadgetAbility = null, GadgetAbilityId = null, GadgetAbilityKey = nextKey };
        }

        if (abilityPath is null)
        {
            return observed;
        }

        if (observed.NamedGadgetAbility != abilityPath)
        {
            AbilityGrant grant = WorldState.EffectClass(abilityPath);
            IReadOnlyCollection<ObjectExport> existing = raid.Imports.Exports.Records.Values as IReadOnlyCollection<ObjectExport>
                ?? [.. raid.Imports.Exports.Records.Values];
            StaticObjectExport? package = existing.OfType<StaticObjectExport>()
                .FirstOrDefault(record => record.OuterGuid == 0 && record.Path == grant.Package);
            List<StaticObjectExport> records = [];
            ulong nextGuid = FirstObservedGadgetAbilityGuid;
            if (package is null)
            {
                uint packageChecksum = raid.State.Replication.Catalog.Class(ClassPaths.Package).Checksum;
                package = new StaticObjectExport(nextGuid, 0, grant.Package, packageChecksum, false);
                nextGuid += 2;
            }

            records.Add(package);
            StaticObjectExport classDefault = new(nextGuid, package.Guid, $"Default__{grant.ClassName}", grant.ExportChecksum, false);
            records.Add(classDefault);
            ReliableKey naming = sender.Queue(Bunches.Exports(new ObjectExports(records), [classDefault.Guid]));
            return observed with
            {
                GadgetAbilityNaming = naming,
                NamedGadgetAbility = abilityPath,
                NamedGadgetAbilityGuid = classDefault.Guid,
            };
        }

        if (observed.GadgetAbilityNaming is { } pending && sender.Pending(pending))
        {
            return observed;
        }

        int baseKey = observed.GadgetAbilityKey == 0 ? -1 : observed.GadgetAbilityKey;
        int arrayKey = observed.GadgetAbilityKey + 1;
        int id = observed.NextGadgetAbilityId;
        GrantedAbility[] abilities = [new(id, id, observed.NamedGadgetAbilityGuid)];
        sender.Queue(Bunches.Actor(channel, raid.State.AbilityGrantsAdded(other, arrayKey, baseKey, abilities).Write));
        return observed with
        {
            GadgetAbility = abilityPath,
            GadgetAbilityId = id,
            GadgetAbilityKey = arrayKey,
            NextGadgetAbilityId = id + 1,
        };
    }

    // A look Host replaced after the character opened goes out as a new skin selection. The character's channel delivers
    // it in order; movement frames do not wait for it.
    private static ObservedPlayer SendLook(RaidWorld raid, ReliableSender sender, WorldPlayer other, int channel, ObservedPlayer observed, PlayerAppearance? look)
    {
        sender.Queue(Bunches.Actor(channel, raid.State.SkinSelectionContent(other, look).Write));
        return observed with { Look = look };
    }

    private static ObservedPlayer SendObservedFrame(IPlayerChannelsContext player, ReliableSender sender, RaidPlayer member, int channel, ObservedPlayer observed,
        PlayerMotion motion, double now)
    {
        RaidWorld raid = player.Raid;
        observed = Confirmed(sender, observed);
        // A reset clears the receiver's history. Wait for its outcome before sending another frame, and for that of a frame
        // larger than a packet.
        if ((observed.State is null && observed.InFlight.Length != 0) || observed.InFlight.Any(sent => sender.PendingInPieces(sent.Key)))
        {
            return observed;
        }

        IReadOnlyDictionary<int, PendulumSlot> state = ObservedState(player, member, motion);
        // The client may already have overwritten a baseline this far back; a reset frame starts from the defaults.
        bool reset = observed.State is null || motion.Tick - observed.Tick >= PendulumFrames.History;
        if (!reset && PawnBlackboardFrames.WithEndedSlots(state, observed.State!) is { } kept)
        {
            state = kept;
        }
        else
        {
            reset = true;
        }

        ActorContentBlock frame = reset
            ? raid.State.BlackboardFrame(0, motion.Tick, state, new Dictionary<int, PendulumSlot>(), PendulumCodec.Others)
            : raid.State.BlackboardFrame(observed.Tick, motion.Tick, state, observed.State!, PendulumCodec.Others);
        // Aim pitch rides with the frame in one block when it changed.
        ushort pitch = WorldState.CompressedPitch(motion.Pitch);
        if (pitch != observed.Pitch)
        {
            frame = WorldState.Merge(raid.State.ObservedPitch(pitch), frame);
        }

        ObservedFrame sent = new(sender.QueueUnreliable(Bunches.Actor(channel, frame), UnreliableContent.CharacterFrame), motion.Tick, state, pitch);
        return observed with
        {
            Stage = ObservedStage.Visible,
            State = reset ? null : observed.State,
            SentAt = now,
            SentTick = motion.Tick,
            InFlight = reset ? [sent] : [.. observed.InFlight.TakeLast(MaxObservedFramesInFlight - 1), sent],
            Keys = [],
        };
    }

    // The other character's state at a movement tick as this client sees it, with its interaction in its interactor (the
    // client animates it). The interaction and its animation set are named only while this client has the interaction (a
    // loot container or door button it was given); otherwise they go as none. A downed character being knocked out has the
    // attacker's character (by its network id, 0 for none) in its downed node, and every character its skills.
    private static IReadOnlyDictionary<int, PendulumSlot> ObservedState(IPlayerChannelsContext player, RaidPlayer member, PlayerMotion motion)
    {
        bool interactionKnown = motion.Interaction is not { } shown || player.HasInteraction(shown.Current);
        return member.Observed.At(player.Raid.GameData.Data, motion, interactionKnown, KnockoutNodeValues.Attacker(player.Raid, member));
    }

    // The observed player with its baseline moved to the newest frame the client confirmed; lost or forgotten
    // frames are dropped.
    private static ObservedPlayer Confirmed(ReliableSender sender, ObservedPlayer observed)
    {
        ObservedPlayer result = observed;
        List<ObservedFrame> waiting = [];
        foreach (ObservedFrame frame in observed.InFlight)
        {
            if (sender.Arrived(frame.Key) is true && frame.Tick > result.Tick)
            {
                result = result with { Tick = frame.Tick, State = frame.State, Pitch = frame.Pitch };
            }
            else if (sender.Pending(frame.Key))
            {
                waiting.Add(frame);
            }
        }

        return result with { InFlight = [.. waiting.Where(frame => frame.Tick > result.Tick)] };
    }

    // What this client has of another player: how far its actors' delivery got, the reliable bunches it waits
    // for, the newest movement frame it confirmed (tick, state, aim pitch), when and which tick was last sent, the
    // unreliable frames whose delivery is not known yet, the look its character was last sent, the position in the
    // player's hit log up to which it was shown their hits, the bunch naming their character's health component, the
    // emote and the crafting it was last shown, the emotes whose animation sequences it was named, the life state, the
    // stamina and the hands it was shown, whether it was shown lying on the crouched capsule, which of the player's clients
    // moves the character it has and the number of the character's opening.
    private readonly record struct ObservedPlayer(ObservedStage Stage, uint Tick = 0,
        IReadOnlyDictionary<int, PendulumSlot>? State = null, double SentAt = 0, ushort Pitch = 0, uint SentTick = 0)
    {
        public ReliableKey[] Keys { get; init; } = [];

        public int Client { get; init; }

        public int Opening { get; init; }

        public ObservedLife Life { get; init; }

        public ShownStamina Stamina { get; init; }

        public ShownHands Hands { get; init; }

        public bool Crouched { get; init; }

        public PlayerAppearance? Look { get; init; }

        public ObservedFrame[] InFlight { get; init; } = [];

        public long HitCursor { get; init; }

        public ShieldVitals Shield { get; init; }

        public bool ShieldSent { get; init; }

        public ReliableKey? HealthNaming { get; init; }

        public PlayerEmote? Emote { get; init; }

        public IReadOnlyList<EmoteDefinition>? NamedEmotes { get; init; }

        public FieldWorkState FieldWork { get; init; } = FieldWorkState.None;

        public int HealingCloudSequence { get; init; }

        public string? GadgetAbility { get; init; }

        public int? GadgetAbilityId { get; init; }

        public int GadgetAbilityKey { get; init; }

        public int NextGadgetAbilityId { get; init; } = 1;

        public ReliableKey? GadgetAbilityNaming { get; init; }

        public string? NamedGadgetAbility { get; init; }

        public ulong NamedGadgetAbilityGuid { get; init; }
    }

    // An unreliable movement frame sent to this client.
    private readonly record struct ObservedFrame(ReliableKey Key, uint Tick, IReadOnlyDictionary<int, PendulumSlot> State, ushort Pitch);
}
