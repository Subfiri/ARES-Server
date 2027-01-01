using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Players;

/// <summary>
/// Another player's life state as one client was shown it: the character's life state, the tags its downed, dead,
/// electrified, burning, heavy-load and grabbed effects grant in its tag counts, its health, weight and speed attributes (its
/// attribute set is created on the client when the character shows up) and its knockout, revive and loot interactions'
/// states (named to the client with the character's links).
/// </summary>
/// <param name="Status">The life state shown; one an ARC holds on to has its own (<see cref="PlayerStateStatus.Crabbed"/>).</param>
/// <param name="Tags">The tags shown in the character's tag counts.</param>
/// <param name="Health">The health attributes shown.</param>
/// <param name="Weight">The carried weight and carrying limit shown; null while the client has the defaults.</param>
/// <param name="MaxSpeed">The speed attribute shown, which a heavy load, an electric shock and an ARC's hold lower.</param>
/// <param name="Interactions">The knockout, revive and loot interactions' states shown.</param>
internal readonly record struct ObservedLife(
    PlayerStateStatus Status,
    IReadOnlyList<string> Tags,
    HealthAttributes Health,
    WeightAttributes? Weight,
    float MaxSpeed,
    DownedInteractionStates Interactions)
{
    // The bunch that showed the last change: the next change waits until the client answered it.
    private ReliableKey? Sent { get; init; }

    // The interaction that pulls ARCs off the character, as shown.
    private GrabRemovalShown Removal { get; init; } = GrabRemovalShown.Disabled;

    // What the shown tags and speed come from; null until they were first worked out. While it stays the same, so do they.
    private Condition? Cause { get; init; }

    /// <summary>A character that just showed up alive, with its attribute set created with these values.</summary>
    /// <param name="health">The health values the attribute set was created with.</param>
    /// <param name="weight">The weight values the attribute set was created with, if any.</param>
    /// <returns>The life state shown.</returns>
    public static ObservedLife Opened(HealthAttributes health, WeightAttributes? weight) =>
        new(PlayerStateStatus.Alive, [], health, weight, SpeedAttributes.Default.MaxSpeed, DownedInteractionStates.Disabled);

    /// <summary>The carried weight and carrying limit other players are shown: a dead character carries nothing.</summary>
    /// <param name="member">The player.</param>
    /// <returns>The values; null while the player's own client was shown none.</returns>
    public static WeightAttributes? WeightOf(RaidPlayer member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return member is { CarriedWeight: { } carried, Vitals.Status: PlayerStateStatus.Dead } ? carried with { Weight = 0 } : member.CarriedWeight;
    }

    /// <summary>
    /// Shows the client another player's life state as it changed, in one bunch on the character's channel, in the order
    /// the game sends it: the character's life state, its attribute set (the health and weight values that changed; the speed
    /// its load, an electric shock or an ARC's hold leaves it), the tag counts change (the downed status's tags; the crawl's
    /// tag while the character crawls; the dead effect's tags; the tags of an electric shock's stun, then of its immunity;
    /// those of a load over the carrying limit; those of an ARC's hold, then of its release), then the
    /// knockout and revive interactions (usable on a downed character, the knockout ongoing while a player holds it) and,
    /// on death, the loot interaction, and last the one that pulls ARCs off the character. While the client has not answered the last bunch nothing more is sent: what changes
    /// meanwhile goes as one bunch after the answer, from what the client was shown last to how the player is then, so that
    /// changes do not pile up for a client that is slow to answer.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="sender">The client's sender.</param>
    /// <param name="other">The observed player's actors.</param>
    /// <param name="member">The observed player: their character's vitals, load, electric shock and the hold on it.</param>
    /// <param name="channel">The character's channel on this client.</param>
    /// <param name="life">What the client was shown.</param>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>What the client is shown now.</returns>
    public static ObservedLife Show(RaidWorld raid, ReliableSender sender, WorldPlayer other, RaidPlayer member, int channel, ObservedLife life, double now)
    {
        ArgumentNullException.ThrowIfNull(raid);
        ArgumentNullException.ThrowIfNull(sender);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(member);
        if (life.Sent is { } sent && sender.Pending(sent))
        {
            return life;
        }

        PlayerVitals vitals = member.Vitals;
        GrabbedPhase grabbed = member.Grabs.PhaseAt(now);
        Condition cause = new(vitals.Status, vitals.Crawling, member.Electrification.PhaseAt(now), grabbed, member.Burning.IsBurning,
            member.Cold is { FreezingSince: not null } cold ? cold.Effect.Tag : null, member.Gas.SinceAt(now) is not null, member.Seated, vitals.HeldInPlace, vitals.IsGettingUp(now),
            PlayerChannels.LoadOf(raid, member) with { Grabbed = grabbed == GrabbedPhase.Held }, HandsOf(raid, member), member.IsTagged(now));
        HealthAttributes health = HealthAttributes.Of(vitals);
        WeightAttributes? weight = WeightOf(member);
        DownedInteractionStates wanted = DownedInteractionStates.Of(vitals);
        GrabRemovalShown removal = GrabRemovalShown.Of(member.Grabs);
        if (cause == life.Cause && health == life.Health && weight == life.Weight && wanted == life.Interactions && removal == life.Removal)
        {
            // Nearly always: this runs for every player on every other player's every update.
            return life;
        }

        IReadOnlyList<string> tags = cause == life.Cause ? life.Tags : TagsOf(raid, cause);
        float maxSpeed = cause.Load.Input(cause.Shock == ElectrifiedPhase.Stunned).Attributes.MaxSpeed;
        PlayerStateStatus status = cause is { Status: PlayerStateStatus.Alive, Grabbed: GrabbedPhase.Held } ? PlayerStateStatus.Crabbed : cause.Status;
        ObservedLife current = new(status, tags, health, weight, maxSpeed, wanted) { Cause = cause, Removal = removal };
        return ShowChange(raid, sender, other, channel, life, current);
    }

    // Sends what differs between what the client was shown and how the player is now, if anything does.
    private static ObservedLife ShowChange(RaidWorld raid, ReliableSender sender, WorldPlayer other, int channel, ObservedLife life, ObservedLife current)
    {
        (PlayerStateStatus status, IReadOnlyList<string> tags, HealthAttributes health, WeightAttributes? weight, float maxSpeed, DownedInteractionStates wanted) = current;
        string[] removed = [.. life.Tags.Except(tags, StringComparer.Ordinal)];
        string[] added = [.. tags.Except(life.Tags, StringComparer.Ordinal)];
        DownedInteractionStates shown = life.Interactions;
        if (status == life.Status && removed.Length + added.Length == 0 && health == life.Health && weight == life.Weight && maxSpeed.Equals(life.MaxSpeed)
            && wanted == shown && current.Removal == life.Removal)
        {
            return life with { Cause = current.Cause };
        }

        WorldState state = raid.State;
        DownedInteractions interactions = state.DownedInteractionsOf(other);
        List<Action<BitWriter>> blocks = [];
        if (status != life.Status)
        {
            blocks.Add(state.PawnStatusContent(status).Write);
        }

        if (health != life.Health || weight != life.Weight || !maxSpeed.Equals(life.MaxSpeed))
        {
            blocks.Add(state.ObservedAttributesContent(other, health, life.Health, weight is { } carried ? (carried, life.Weight) : null,
                maxSpeed.Equals(life.MaxSpeed) ? null : maxSpeed).Write);
        }

        if (removed.Length + added.Length > 0)
        {
            blocks.Add(state.TagCountChange(other, Resolve(raid, removed), Resolve(raid, added)).Write);
        }

        if (wanted.Knockout != shown.Knockout)
        {
            blocks.Add(state.DownedInteractionContent(interactions.Knockout, false, wanted.Knockout).Write);
        }

        if (wanted.Revive != shown.Revive)
        {
            blocks.Add(state.DownedInteractionContent(interactions.Revive, false, wanted.Revive).Write);
        }

        if (wanted.Loot != shown.Loot)
        {
            blocks.Add(state.DownedInteractionContent(interactions.Loot, true, wanted.Loot).Write);
        }

        if (current.Removal != life.Removal)
        {
            blocks.Add(state.GrabRemovalContent(other, current.Removal, life.Removal).Write);
        }

        ReliableKey key = sender.Queue(Bunches.Actor(channel, writer => blocks.ForEach(block => block(writer))));
        return current with { Sent = key };
    }

    // The tags a condition's effects grant: the downed or dead character's or the electric shock's, then the heavy load's, the
    // fire's, those of an ARC's hold, the cold's, the gas's, those of a capsule's seat, those of a knockout's or defibrillator's hold and those of a revived character getting up.
    private static string[] TagsOf(RaidWorld raid, Condition cause)
    {
        string[] tags = [.. TagsOf(raid, cause.Status, cause.Crawling, cause.Shock).Union(LoadTags(cause.Load.Load), StringComparer.Ordinal)];
        if (cause.Burning)
        {
            tags = [.. tags, GameNames.BurningTags.Burning];
        }

        tags = cause.Grabbed switch
        {
            GrabbedPhase.Held => [.. tags.Union([.. GrabbedEffects.Damage.GrantedTags, .. GrabbedEffects.Block.GrantedTags], StringComparer.Ordinal)],
            GrabbedPhase.Released => [.. tags.Union(GrabbedEffects.Release.GrantedTags, StringComparer.Ordinal)],
            _ => tags,
        };
        tags = cause.Freezing is { } freezing ? [.. tags, freezing] : tags;
        tags = cause.Gassed ? [.. tags.Union(GassedEffects.StaminaDrain.GrantedTags, StringComparer.Ordinal)] : tags;
        tags = cause.Seated ? [.. tags.Union(ExtractingEffects.Immobilized.GrantedTags, StringComparer.Ordinal)] : tags;
        tags = cause.HeldInPlace ? [.. tags.Union(ImmobilizedEffect.Definition.GrantedTags, StringComparer.Ordinal)] : tags;
        tags = cause.GettingUp ? [.. tags.Union(GettingUpEffect.Definition.GrantedTags, StringComparer.Ordinal)] : tags;
        if (cause.Tagged)
        {
            tags = [.. tags.Union([GameNames.TaggedTags.Tagged], StringComparer.Ordinal)];
        }

        return [.. tags.Union(CarryingTags(cause.Hands), StringComparer.Ordinal)];
    }

    // The tags of a raider with an object in their hands, and of one who is putting it down.
    private static IEnumerable<string> CarryingTags(ObservedHands hands) => hands.Full
        ? [hands.Dropping ? GameNames.CarryingTags.Drop : GameNames.CarryingTags.Carry, .. hands.Vaults ? GameNames.CarryingTags.Granted.Except(GameNames.CarryingTags.NotWithVaulting, StringComparer.Ordinal) : GameNames.CarryingTags.Granted]
        : [];

    private static ObservedHands HandsOf(RaidWorld raid, RaidPlayer member)
    {
        CarryingHands hands = raid.Carryables.Hands(member.Id);
        return hands.Object is null ? default : new ObservedHands(true, hands.Dropping, member.Skills.Has(GameNames.SkillTags.CarryableVaulting));
    }

    // The tags the character's downed and dead effects grant: the downed status's while down or dead, the movement
    // bleed's while it crawls, the dead effect's once dead. Up, those of its electric shock's stun or immunity.
    private static string[] TagsOf(RaidWorld raid, PlayerStateStatus status, bool crawling, ElectrifiedPhase shock)
    {
        PlayerDownedDefinition downed = raid.GameData.Data.PlayerDowned;
        return status switch
        {
            PlayerStateStatus.Dbno => [.. downed.StatusEffect.GrantedTags.Concat(crawling ? downed.MovementBleedEffect.GrantedTags : []).Distinct(StringComparer.Ordinal)],
            PlayerStateStatus.Dead => [.. downed.StatusEffect.GrantedTags.Concat(GameNames.DownedTags.DeadEffectGrantedTags).Distinct(StringComparer.Ordinal)],
            _ => shock switch
            {
                ElectrifiedPhase.Stunned or ElectrifiedPhase.StunnedOnly => [.. ElectrifiedEffects.Stun.GrantedTags],
                ElectrifiedPhase.Immune => [.. ElectrifiedEffects.Immunity.GrantedTags],
                _ => [],
            },
        };
    }

    // The tags the effects of carrying too much grant.
    private static IEnumerable<string> LoadTags(CarriedLoad load) => load switch
    {
        CarriedLoad.Normal => [],
        CarriedLoad.OverEncumbered => CarriedLoadEffects.Heavy.GrantedTags,
        _ => CarriedLoadEffects.Heavy.GrantedTags.Concat(CarriedLoadEffects.SuperHeavy.GrantedTags),
    };

    // The tags the game data has, in network form; a tag it lacks is left out.
    private static NetGameplayTag[] Resolve(RaidWorld raid, IEnumerable<string> tags) =>
        [.. tags.Select(raid.GameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()];

    // What the effects on a character come from: its life state, whether it crawls, its electric shock, an ARC's hold on it, fire,
    // the tag of the cold it freezes in, gas, the seat of a capsule, a knockout or defibrillator holding it in place, whether it was revived and still gets up, its load, with the slow of that load or hold, and what it has in its hands.
    private readonly record struct Condition(PlayerStateStatus Status, bool Crawling, ElectrifiedPhase Shock, GrabbedPhase Grabbed, bool Burning, string? Freezing,
        bool Gassed, bool Seated, bool HeldInPlace, bool GettingUp, CarriedMovement Load, ObservedHands Hands, bool Tagged);

    // Whether a raider has an object in their hands, whether they are putting it down and whether they vault with it.
    private readonly record struct ObservedHands(bool Full, bool Dropping, bool Vaults);
}
