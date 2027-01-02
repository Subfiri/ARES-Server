using System.Collections.Immutable;
using System.Text.Json;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Skills;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Codex;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Quests;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>A reserved player of a raid: their frozen loadout and party profiles, appearance, inventory, weapons and spawn.</summary>
public sealed class RaidPlayer
{
    private const double SecondsHurtLately = 5;

    private bool _left;
    private bool _hasPluginResults;
    private bool _departed;
    private bool _connected;
    private PlayerMotion? _motion;
    private PlayerEmote? _emote;
    private FieldWorkState _fieldWork = FieldWorkState.None;
    private PlayerRaidEnd? _end;
    private double _spawnedAt = double.NegativeInfinity;
    private double _taggedUntil = double.NegativeInfinity;
    private readonly Lock _tagLock = new();
    private readonly Dictionary<ulong, ShooterTag> _shooterTags = [];
    private long _shooterTagSequence;
    private readonly Func<double> _clock;
    private readonly long? _map;
    // What each item sells for, by asset id.
    private readonly IReadOnlyDictionary<long, int> _worth;
    // Makes the weapon simulation of a new client, which tells the raid of its shots as the last one's did.
    private readonly Func<RaidWeapons, RaidWeapons> _newWeapons;
    private readonly RaidEmotes _raidEmotes;
    private IReadOnlyList<EmoteDefinition> _emotes;

    internal RaidPlayer(RaidGameData gameData, long id, PlayerLoadout loadout, IReadOnlyList<CompactPlayerProfile> profiles, SpawnPlacement spawn,
        PlayerHealingLog healingLog, Func<double> worldTime, Func<double> clock, long? mapCondition = null)
    {
        _clock = clock;
        _raidEmotes = gameData.Emotes;
        _emotes = gameData.Emotes.List;
        Id = id;
        Loadout = loadout;
        Profiles = profiles;
        Spawn = spawn;
        Skills = new CharacterSkills(gameData.Data, gameData.Skills, CombineSkills(loadout, gameData.Items.Definitions, gameData.Data.Items.AugmentsByAssetId));
        Observed = new ObservedStates(Skills.InFrames);
        Inventory = new RaidInventory(gameData.Items, loadout, Skills.Has(GameNames.SkillTags.ReducedWeaponEncumbrance), gameData.Settings.GearWearRate);
        if (gameData.Map.Onboarding is { } onboarding)
        {
            StartingKit.Give(Inventory, onboarding.StartingItems, gameData.Data.Items.All);
        }

        Stamina = SkilledCharacter.Stamina(Skills);
        LootReveal = SkilledCharacter.Searches(Skills);
        Vitals = new PlayerVitals(gameData.PlayerVitals, gameData.PlayerDamage, Inventory, gameData.Data.PlayerDowned, gameData.PlayerDowned, worldTime,
            SkilledCharacter.Downed(Skills));
        Checkpoints = gameData.Map.Onboarding is { } raid ? new PlayerCheckpoints(raid, spawn, Vitals) : null;
        HurtLately = new DamageCooldown(Vitals, SecondsHurtLately);
        Electrification = new PlayerElectrification(Vitals);
        Burning = new PlayerBurning(Vitals);
        Gas = new PlayerGas(Vitals);
        Grabs = new PlayerGrabs(Vitals, Skills.Has(GameNames.SkillTags.AutomaticTickDetach) ? gameData.AugmentSkills.AntiTickDetachDelaySeconds : null);
        StaminaBoost = Skills.Value(GameNames.SkillTags.DamageStaminaBoost) is { } boost
            ? new DamageStaminaBoost(Vitals, boost, () => StaminaLeft is { RechargeBlockedByFumes: true })
            : null;
        ShieldBreakBoost = Skills.Has(GameNames.SkillTags.ArmorBreakAdrenalineShot)
            ? new ShieldBreakStaminaBoost(Vitals, gameData.AugmentSkills, () => StaminaLeft is { RechargeBlockedByFumes: true })
            : null;
        ShieldBreakSmoke = Skills.Has(GameNames.SkillTags.EmergencySmoke) ? new ShieldBreakSmoke(Vitals, gameData.AugmentSkills) : null;
        RevivalCloud = Skills.Has(GameNames.SkillTags.RevivalTopUp)
            ? new RevivalHealingCloud(gameData.AugmentSkills)
            : null;
        Vitals.Damaged += outcome => DamageTaken += outcome.RawDamage > 0 ? 1 : 0;
        Regeneration = Skills.Has(GameNames.SkillTags.HealthRegeneration) ? new HealthRegeneration(Vitals) : null;
        AugmentRegeneration = (Skills.Value(GameNames.SkillTags.HealthRegenerationAdvanced) ?? Skills.Value(GameNames.SkillTags.HealthRegenerationBasic)) is { } health
            ? new HealthRegeneration(Vitals, health, AugmentHealthRegeneration.PeriodSeconds, Vitals.MaxHealth)
            : null;
        DownedRegeneration = Skills.Has(GameNames.SkillTags.FullBodyTourniquet) ? new DownedHealthRegeneration(Vitals) : null;
        Healing = new PlayerHealing(id, Vitals, gameData.Data.Items, healingLog);
        bool canBash = Skills.Has(GameNames.SkillTags.FirearmBash);
        bool canMobileRepair = Skills.Has(GameNames.SkillTags.MobileRepair);
        double equipMultiplier = Skills.Has(GameNames.SkillTags.Quickdraw) ? RaidWeapons.DefaultQuickdrawEquipMultiplier : 1;
        Weapons = new RaidWeapons(Inventory, gameData.Data, ItemVitals)
        {
            CanBash = canBash,
            CanMobileRepair = canMobileRepair,
            EquipTimeMultiplier = equipMultiplier,
        };
        _newWeapons = last => new RaidWeapons(Inventory, gameData.Data, ItemVitals)
        {
            CanBash = canBash,
            CanMobileRepair = canMobileRepair,
            EquipTimeMultiplier = equipMultiplier,
            DefibTargetVitals = last.DefibTargetVitals,
            OtherVitals = last.OtherVitals,
            Fired = last.Fired,
            Struck = last.Struck,
            Launched = last.Launched,
        };
        Experience = new PlayerExperience(gameData.Experience) { Earns = gameData.Map.Onboarding is null, ExpeditionBonus = loadout.Bonuses.Experience };
        Quests = PlayerQuests.Of(gameData.Quests, loadout.Quests, item => Owned(item).Total, gameData.QuestMap, mapCondition);
        Trials = [.. Quests.Trees.Where(tree => gameData.Trials.Find(tree.Quest) is not null).SelectMany(tree => tree.Goals)];
        Codex = new PlayerCodex(gameData.Codex, loadout.LockedCodexTexts);
        _map = gameData.QuestMap;
        _worth = gameData.Data.Items.ScrapValues;
        Vitals.Died += death => Die(gameData, death);
    }

    /// <summary>The player's user id.</summary>
    public long Id { get; }

    /// <summary>The frozen loadout.</summary>
    public PlayerLoadout Loadout { get; }

    /// <summary>The frozen public squad profiles of the player's party (empty when omitted).</summary>
    public IReadOnlyList<CompactPlayerProfile> Profiles { get; }

    /// <summary>The user ids of the player's party, leader first; its players share one squad.</summary>
    public IReadOnlyList<long> Party { get; init; } = [];

    /// <summary>
    /// The character's appearance and emotes; null for the default look and emotes. Host may replace it while the player is
    /// reserved; the player's channels then send the new look to every client that shows the character, and the new emotes
    /// to the character's own.
    /// </summary>
    public PlayerAppearance? Appearance
    {
        get => Volatile.Read(ref field);
        internal set
        {
            Volatile.Write(ref field, value);
            IReadOnlyList<EmoteDefinition> emotes = _raidEmotes.ListOf(value?.Emotes);
            if (!emotes.SequenceEqual(Emotes))
            {
                Volatile.Write(ref _emotes, emotes);
            }
        }
    }

    /// <summary>
    /// The emotes the character can play, in the order the index of its client's picks points into: those of the wheel in
    /// <see cref="Appearance"/>. Another list only when the emotes changed.
    /// </summary>
    public IReadOnlyList<EmoteDefinition> Emotes => Volatile.Read(ref _emotes);

    /// <summary>Where the player spawns.</summary>
    public SpawnPlacement Spawn { get; }

    /// <summary>The player's inventory containers.</summary>
    public RaidInventory Inventory { get; }

    /// <summary>The skills the player brought into the raid.</summary>
    public CharacterSkills Skills { get; }

    /// <summary>The player's weapon simulation; each client that connects starts a new one.</summary>
    public RaidWeapons Weapons { get; private set; }

    /// <summary>The character's health and shield.</summary>
    public PlayerVitals Vitals { get; }

    /// <summary>Where the player comes back when they go down, in a new player's first raid; null in every other one. Advanced on the game loop only.</summary>
    public PlayerCheckpoints? Checkpoints { get; }

    /// <summary>The hits with damage the character took, for the clients to show.</summary>
    public PlayerHitLog Hits { get; } = new();

    /// <summary>How many times the character took damage in the raid; the raid's game loop counts them.</summary>
    public int DamageTaken { get; private set; }

    /// <summary>Whether the player currently has a fall-damage armor modifier active.</summary>
    public bool FallDamageArmorModifier { get; set; }

    /// <summary>Whether the player landed on a crash pad.</summary>
    public bool OnCrashPad { get; set; }

    /// <summary>Runs for some seconds after every hit, for operators to see what went on around the character.</summary>
    internal DamageCooldown HurtLately { get; }

    /// <summary>What the player's clients reported of the character's place that no motion explains, over the whole raid.</summary>
    internal ReportedMoves ReportedMoves { get; } = new();

    // The hardest push since the character's movement last took one.
    private Push _push = Push.None;

    /// <summary>
    /// Something pushes the character: an ARC's blast or charge, another player's ability. The hardest push of a tick counts;
    /// none moves an <see cref="Invulnerable"/> character.
    /// </summary>
    /// <param name="push">The push.</param>
    public void Shove(Push push) => _push = Invulnerable ? Push.None : _push.Or(push);

    // Raid clock from which on the body of a walking ARC can hit the character again.
    private double _bumpedUntil = double.NegativeInfinity;

    /// <summary>The body of a walking ARC runs into the character.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="seconds">How long none can do so again.</param>
    /// <returns>False when one did a moment ago, so this one does nothing.</returns>
    internal bool Bump(double now, double seconds)
    {
        if (now < _bumpedUntil)
        {
            return false;
        }

        _bumpedUntil = now + seconds;
        return true;
    }

    /// <summary>Takes the push the character got since the last time.</summary>
    /// <returns>The push, or <see cref="Push.None"/>.</returns>
    internal Push TakePush()
    {
        Push push = _push;
        _push = Push.None;
        return push;
    }

    /// <summary>The electric shock running on the character: its stun and slow, then its immunity.</summary>
    public PlayerElectrification Electrification { get; }

    /// <summary>The burns of the player's character.</summary>
    public PlayerBurning Burning { get; }

    /// <summary>The ARCs that hold on to the player's character.</summary>
    public PlayerGrabs Grabs { get; }

    /// <summary>What the cold of the raid's map condition does to the character; null in a raid without it.</summary>
    public PlayerCold? Cold { get; internal set; }

    /// <summary>What the wind of the raid's map condition does to the character's shield; null in a raid without it.</summary>
    public WindShieldDrain? WindDrain { get; internal set; }

    /// <summary>World time lightning last struck close to the character; negative infinity before it did.</summary>
    public double StruckAt
    {
        get => Volatile.Read(ref field);
        internal set => Volatile.Write(ref field, value);
    } = double.NegativeInfinity;

    /// <summary>The gas the character breathed.</summary>
    public PlayerGas Gas { get; }

    /// <summary>The healing items' effects running on the character.</summary>
    public PlayerHealing Healing { get; }

    /// <summary>The stamina hits give the character; null without the skill for it.</summary>
    public DamageStaminaBoost? StaminaBoost { get; }

    /// <summary>The stamina a character gets when its shield breaks (Emergency Adrenaline); null without the skill for it.</summary>
    public ShieldBreakStaminaBoost? ShieldBreakBoost { get; }

    /// <summary>The smoke grenades a character lets fall when its shield breaks (Emergency Smoke); null without the skill for it.</summary>
    public ShieldBreakSmoke? ShieldBreakSmoke { get; }

    /// <summary>The healing cloud a character releases when it is revived (Cloud of Renewal); null without the skill for it.</summary>
    public RevivalHealingCloud? RevivalCloud { get; }

    /// <summary>The health that comes back to the badly hurt character on its own; null without the skill for it.</summary>
    public HealthRegeneration? Regeneration { get; }

    /// <summary>The health that comes back to the character on its own, up to full health; null without an augment for it.</summary>
    public HealthRegeneration? AugmentRegeneration { get; }

    /// <summary>The downed health that comes back to the downed character while it lies still; null without an augment for it.</summary>
    public DownedHealthRegeneration? DownedRegeneration { get; }

    /// <summary>The experience the player earns in the raid, until their raid ends (<see cref="End"/>).</summary>
    public PlayerExperience Experience { get; }

    /// <summary>The quests the player is on, which the raid counts until the player's raid ends (<see cref="End"/>).</summary>
    public PlayerQuests Quests { get; }

    /// <summary>The player's Trials, which the raid counts with their quests; in an order that stays.</summary>
    public ImmutableArray<GoalProgress> Trials { get; }

    /// <summary>What the player can still unlock in the Codex, until their raid ends.</summary>
    public PlayerCodex Codex { get; }

    /// <summary>What the raid counts for the player's statistics, until their raid ends.</summary>
    public PlayerTally Tally { get; } = new();

    /// <summary>The player's way through the raid and what happened to them on it, for their end-of-round screen.</summary>
    internal PlayerJourney Journey { get; } = new();

    /// <summary>How the player's character searches containers, from its skills.</summary>
    public LootRevealModifiers LootReveal { get; set; }

    /// <summary>
    /// The stamina attributes and skill values of the player's character, from its skills. A change takes effect on the
    /// character's next frame. The load it carries is not part of it: the raid adds that.
    /// </summary>
    public StaminaProfile Stamina { get; set; }

    /// <summary>
    /// The carried weight and carrying limit as the player's own client was last shown them, which other players see too;
    /// null until it was. Its load follows from it (<see cref="PlayerChannels.LoadOf"/>).
    /// </summary>
    public WeightAttributes? CarriedWeight { get; set; }

    /// <summary>The stamina the player's character has left, which a new connection of the player goes on with; null until it has moved.</summary>
    public StaminaState? StaminaLeft { get; set; }

    /// <summary>The player has left the raid (surrendered, their reservation ended, or a server error dropped them); they cannot rejoin it.</summary>
    public bool Left => Volatile.Read(ref _left);

    /// <summary>
    /// The player left with an extraction elevator: their character is gone from the raid while their client finishes
    /// the round; they leave the raid (<see cref="Left"/>) when their connection closes.
    /// </summary>
    public bool Departed => Volatile.Read(ref _departed);

    /// <summary>The player's channels have started at least once: they connected to the raid.</summary>
    public bool Connected => Volatile.Read(ref _connected);

    /// <summary>
    /// How the player's raid ended and what they carry home, frozen when they departed with an elevator, died or left the raid;
    /// null before that, for a player who left without ever connecting, and when an item sits where Host cannot keep it.
    /// </summary>
    public PlayerRaidEnd? End => Volatile.Read(ref _end);

    /// <summary>The character's latest simulated movement, which other players see; null before its simulation starts.</summary>
    public PlayerMotion? Motion => Volatile.Read(ref _motion);

    /// <summary>The character's frame states as the other players' clients get them.</summary>
    internal ObservedStates Observed { get; }

    /// <summary>The character's latest emote, which other players see; null before its first.</summary>
    public PlayerEmote? Emote => Volatile.Read(ref _emote);

    /// <summary>What the character crafts, salvages and repairs, which other players see and hear.</summary>
    public FieldWorkState FieldWork => Volatile.Read(ref _fieldWork);

    /// <summary>
    /// An operator made the player vanish: ARCs do not perceive them and the other players' clients do not show their
    /// character.
    /// </summary>
    public bool Vanished
    {
        get => Volatile.Read(ref field);
        internal set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// An operator made the character invulnerable (<see cref="PlayerVitals.Invulnerable"/>): no hit takes its health or wears
    /// its shield, nothing pushes, stuns, gasses or grabs it, and downed it neither bleeds out nor can be knocked out. ARCs and
    /// raiders still attack it, and an operator's own damage, down and kill still work.
    /// </summary>
    public bool Invulnerable
    {
        get => Vitals.Invulnerable;
        internal set
        {
            Vitals.Invulnerable = value;
            _push = value ? Push.None : _push;
        }
    }

    /// <summary>
    /// The character is in a pod of a MultiProbe capsule, where nothing hurts it: guess 10
    /// (docs/content-files/extraction-capsules.md), which the operator can turn off.
    /// </summary>
    public bool Sheltered
    {
        get => Volatile.Read(ref field);
        internal set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// The character is in the seat of a MultiProbe capsule's pod (<see cref="Ares.Structs.Game.Characters.ExtractingEffects.Immobilized"/>):
    /// it cannot move or act, and ARCs do not perceive it.
    /// </summary>
    public bool Seated
    {
        get => Volatile.Read(ref field);
        internal set => Volatile.Write(ref field, value);
    }

    /// <summary>Raid clock at which the character was first spawned for the player's client; null before that.</summary>
    public double? SpawnedAt => Volatile.Read(ref _spawnedAt) is var at && double.IsFinite(at) ? at : null;

    /// <summary>
    /// The character's body once it died: it stays in the raid with the items the player dropped, also after the player
    /// left. Null while the character lives. Owned by the raid's game loop.
    /// </summary>
    public PlayerBody? Body { get; private set; }

    /// <summary>
    /// Whether the player's character stays in the raid when the player leaves it: it was spawned, did not leave with an
    /// elevator and took no kit along after a server error (<see cref="Returned"/>), which would then be in the raid too. One
    /// still alive is killed in place (see <see cref="RaidWorld.Tick"/>) and leaves its body.
    /// </summary>
    public bool LeavesBody => Connected && SpawnedAt is not null && !Departed && !Returned;

    /// <summary>A server error took the player out of the raid: they keep what is left of the loadout they brought in.</summary>
    public bool Returned => End is { Outcome: RaidOutcomes.Returned };

    // A player who connected and leaves without having departed has lost the raid: only the Safe Pocket items come home.
    // The result is frozen before the player is marked as left, so whoever sees Left also sees the result.
    internal void Leave()
    {
        if (Connected)
        {
            Freeze(RaidOutcomes.Lost);
        }

        Electrification.Close();
        Burning.Close();
        Gas.Close();
        Grabs.Close();
        Cold?.Close();
        if (!Left)
        {
            LeftAt = _clock();
        }

        Volatile.Write(ref _left, true);
    }

    /// <summary>Raid clock at which the player left the raid; zero until they have (<see cref="Left"/>).</summary>
    internal double LeftAt { get; private set; }

    /// <summary>Whether the plugins were asked what they add to the player's result.</summary>
    internal bool HasPluginResults => Volatile.Read(ref _hasPluginResults);

    // Called once by the game loop, after the player left: nothing else changes the result then.
    internal void AddPluginResults(IReadOnlyDictionary<string, JsonElement>? results)
    {
        if (results is not null && End is { } end)
        {
            Volatile.Write(ref _end, end with { Plugins = results });
        }

        Volatile.Write(ref _hasPluginResults, true);
    }

    // A server error dropped the player: unless their raid had ended before, what is left of the kit they brought comes home.
    // It gets nobody out of a knockout, though: a downed player has lost the raid and dies where they lie, which leaves their
    // body.
    internal void LeaveAfterError()
    {
        bool lost = End is null && Vitals.IsDbno;
        if (Vitals.Knockout is { } knockout)
        {
            Vitals.InterruptKnockout(knockout.Attacker);
        }

        if (!lost)
        {
            Freeze(RaidOutcomes.Returned);
        }

        Leave();
        if (lost)
        {
            Vitals.Kill(PlayerDeathCause.Abandoned);
        }
    }

    // Called by the channel that owns the inventory at the departure tick; the player cannot change it afterwards.
    internal void Depart()
    {
        Freeze(RaidOutcomes.Extracted);
        Electrification.Close();
        Burning.Close();
        Gas.Close();
        Grabs.Close();
        Cold?.Close();
        Volatile.Write(ref _departed, true);
    }

    // Number of the player's client: each one that connects to the raid counts its input frames anew.
    internal int Client { get; private set; }

    // Called before the player's channels start. A client that connects again starts its character anew, with the first gun in
    // hand, so what the last client had in hand (a thrown Snap Hook, a reload) ended with it, and so did a push it never took
    // and the stamina gas cost meanwhile.
    internal void NewClient()
    {
        Client++;
        _push = Push.None;
        Gas.StartAnew();
        if (!Connected)
        {
            return;
        }

        Weapons = _newWeapons(Weapons);
        Healing.Rebase();
    }

    // What decides whether the character may use a healing item: its vitals, and its stamina once its simulation has one.
    internal RaiderVitals ItemVitals() => StaminaLeft is { } stamina
        ? Healing.Vitals with { Stamina = stamina.Stamina, MaxStamina = stamina.Maximum, StaminaRechargeBlocked = stamina.RechargeBlockedByFumes }
        : Healing.Vitals;

    // Called once the player's channels have started.
    internal void Connect() => Volatile.Write(ref _connected, true);

    // The death loses the raid at once (a later leave keeps it) and leaves the body: the Safe Pocket items go home when
    // the settings keep them, or when the player already left and took them; otherwise they drop with the rest.
    private void Die(RaidGameData gameData, PlayerDeath death)
    {
        bool keepSafePocket = gameData.PlayerDowned.KeepSafePocketOnDeath || Left;
        Freeze(RaidOutcomes.Lost, keepSafePocket);
        Body = new PlayerBody(death.At, Inventory.DeathDrops(gameData.Data.PlayerDowned, gameData.Data.Items, keepSafePocket),
            gameData.PlayerDowned.BodyLifetimeSeconds);
    }

    // The first outcome stays: a departed player who later leaves keeps their extraction, a dead one their loss. An
    // inventory Host cannot keep leaves no result, so Host returns the original loadout unchanged. A lost raid without
    // the Safe Pocket brings nothing home. The player's experience is final from then on.
    private void Freeze(string outcome, bool keepsItems = true)
    {
        if (End is not null)
        {
            return;
        }

        double seconds = SpawnedAt is { } spawned ? _clock() - spawned : 0;
        ExperienceReport experience = Experience.Finish(seconds, outcome == RaidOutcomes.Extracted);
        foreach (long item in Quests.Items)
        {
            (long total, long secured) = Owned(item, keepsItems);
            Quests.Own(item, total, secured);
        }

        IReadOnlyList<QuestProgress> quests = Quests.Finish(outcome == RaidOutcomes.Extracted);
        IReadOnlyList<int> texts = Codex.Finish(outcome == RaidOutcomes.Extracted);
        try
        {
            IReadOnlyList<CarriedItem> items = keepsItems ? Inventory.CarriedHome(outcome) : [];
            PlayerRaidEnd end = new(outcome, items)
            {
                Experience = experience.Total,
                Seconds = seconds,
                Quests = quests,
                CodexTexts = texts,
                Stats = Tally.Finish(SpawnedAt is not null && _map is { } map && outcome != RaidOutcomes.Returned ? OfRound(map, outcome, items, seconds, experience.Total) : []),
            };
            Interlocked.CompareExchange(ref _end, end, null);
        }
        catch (InvalidOperationException)
        {
        }
    }

    // What the player's statistics say of the raid as a whole. One a server error ended counts as neither won nor lost, so it says nothing.
    private IEnumerable<PlayerStat> OfRound(long map, string outcome, IReadOnlyList<CarriedItem> items, double seconds, long experience) =>
    [
        new(PlayerStatEvents.RoundPlayed, map, 1),
        new(outcome == RaidOutcomes.Extracted ? PlayerStatEvents.RoundWon : PlayerStatEvents.RoundLost, map, 1),
        new(PlayerStatEvents.RoundDuration, map, (long)(Math.Max(0, seconds) * 1000)),
        new(PlayerStatEvents.RoundBeganWithValue, map, Worth(Loadout.Items)),
        new(PlayerStatEvents.RoundFinishedWithValue, map, Worth(items.SelectMany(carried => carried.Mods.Select(mod => mod.Item).Prepend(carried.Item)))),
        new(PlayerStatEvents.Experience, 0, experience),
    ];

    // What items sell for, by their durability.
    private long Worth(IEnumerable<InventoryItem> items) =>
        items.Sum(item => ItemRewardPackages.SaleUnitPrice(_worth.GetValueOrDefault(item.GameAssetId), item.Durability) * item.Amount);

    /// <summary>How many of an item the player owns, those in their stash included.</summary>
    /// <param name="item">The item's id, one a quest of theirs asks for: of others the stash is not known.</param>
    /// <param name="keepsSafePocket">Whether the player keeps the Safe Pocket's items when they lose the raid.</param>
    /// <returns>All of them, and those the player keeps whatever happens.</returns>
    internal (long Total, long Secured) Owned(long item, bool keepsSafePocket = true)
    {
        long stash = Loadout.QuestItemsInStash.Where(stashed => stashed.GameAssetId == item).Sum(stashed => stashed.Amount);
        return (stash + Inventory.Carrying(item), stash + (keepsSafePocket ? Inventory.InSafePouch(item) : 0));
    }

    internal void Publish(PlayerMotion motion) => Volatile.Write(ref _motion, motion);

    // Called by the player's own channels when a packet commits.
    internal void PublishEmote(PlayerEmote emote) => Volatile.Write(ref _emote, emote);

    // Called by the player's own channels when a packet commits or their connection closes.
    internal void PublishFieldWork(FieldWorkState state) => Volatile.Write(ref _fieldWork, state);

    // Called by the player's own channels; the first spawn stays, for a client that connects again finds its character where it was.
    internal void Spawned(double at)
    {
        if (!double.IsFinite(Volatile.Read(ref _spawnedAt)))
        {
            Volatile.Write(ref _spawnedAt, at);
        }
    }

    /// <summary>When the player's Tracker Rounds mark ends, in world seconds; negative infinity while unmarked.</summary>
    private double TaggedUntil
    {
        get
        {
            lock (_tagLock)
            {
                return _taggedUntil;
            }
        }
    }

    /// <summary>Whether the player is marked by Tracker Rounds at <paramref name="now"/> (world seconds).</summary>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>True while the mark is active.</returns>
    public bool IsTagged(double now) => now < TaggedUntil;

    /// <summary>Marks the player as tracked for <paramref name="durationSeconds"/> from <paramref name="now"/>, extending any active mark.</summary>
    /// <param name="durationSeconds">How long the mark lasts, in seconds.</param>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>True if the mark was applied or extended.</returns>
    public bool MarkTagged(double durationSeconds, double now)
    {
        if (durationSeconds <= 0 || !double.IsFinite(durationSeconds) || !double.IsFinite(now))
        {
            return false;
        }

        lock (_tagLock)
        {
            _taggedUntil = Math.Max(_taggedUntil, now + durationSeconds);
            return true;
        }
    }

    /// <summary>Whether this shooter currently has any active Tracker Rounds marks to replicate to its client.</summary>
    internal bool HasShooterTags
    {
        get
        {
            lock (_tagLock)
            {
                return _shooterTags.Count > 0;
            }
        }
    }

    /// <summary>Records or refreshes a Tracker Rounds mark made by this shooter for replication via <c>TaggingComponent</c>.</summary>
    internal void MarkTargetTagged(ulong netGuid, long victimPlayerId, WorldArc? arc, Vector3D offset, Vector3D location, double durationSeconds, double now)
    {
        if (netGuid == 0 || durationSeconds <= 0 || !double.IsFinite(durationSeconds) || !double.IsFinite(now))
        {
            return;
        }

        lock (_tagLock)
        {
            long sequence = ++_shooterTagSequence;
            _shooterTags[netGuid] = new ShooterTag(netGuid, victimPlayerId, arc, offset, location, durationSeconds, now + durationSeconds, sequence);
        }
    }

    /// <summary>Returns all active Tracker Rounds marks made by this shooter at <paramref name="now"/>, pruning expired ones.</summary>
    internal IReadOnlyList<ShooterTag> ActiveShooterTags(double now)
    {
        lock (_tagLock)
        {
            if (_shooterTags.Count == 0)
            {
                return [];
            }

            foreach (ulong expired in _shooterTags.Where(tag => now >= tag.Value.ExpiresAt).Select(tag => tag.Key).ToList())
            {
                _shooterTags.Remove(expired);
            }

            return [.. _shooterTags.Values];
        }
    }

    // The skills of the skill tree, and those the worn augment brings.
    internal static IReadOnlyList<SkillRank> CombineSkills(PlayerLoadout loadout, LoadoutDefinitions definitions,
        IReadOnlyDictionary<long, AugmentDefinition> augments)
    {
        LoadoutContents parsed;
        try
        {
            parsed = LoadoutTree.Parse(definitions, loadout);
        }
        catch (InvalidDataException error)
        {
            throw new WorldPreparationException(error.Message);
        }

        if (parsed.Augment is not { } augment
            || !augments.TryGetValue(augment.GameAssetId, out AugmentDefinition? definition)
            || definition.AttachedSkillAssetIds.Count == 0)
        {
            return loadout.Skills;
        }

        IEnumerable<long> brought = definition.AttachedSkillAssetIds.Except(loadout.Skills.Select(skill => skill.SkillAssetId));
        return [.. loadout.Skills, .. brought.Select(skill => new SkillRank(skill, 1))];
    }
}

/// <summary>A character's movement and held weapons at one of its simulation ticks.</summary>
/// <param name="Tick">The owning client's input frame the movement belongs to.</param>
/// <param name="Motion">Position, velocity, facing, stance and locomotion.</param>
/// <param name="Weapons">
/// Weapon simulation variables (equipped guns and gadgets by item type, without item links), then the Snap Hook's move target and
/// pull node.
/// </param>
/// <param name="Pitch">Aim pitch in radians, positive up.</param>
/// <param name="TimeOffset">Time units from the tick's simulation time to the raid's server time.</param>
/// <param name="Interaction">The character's latest interaction as other players see it (times on the character's clock), or null for none.</param>
public sealed record PlayerMotion(uint Tick, PawnMotion Motion, IReadOnlyList<PendulumVariable> Weapons, double Pitch, long TimeOffset,
    PawnInteraction? Interaction = null)
{
    /// <summary>Number of the player's client the tick belongs to: each one that connects to the raid counts its ticks anew.</summary>
    public int Client { get; init; }

    /// <summary>Whether the client says that the character stands on something that can move (<see cref="ReportedGround"/>).</summary>
    public bool OnMovingObject { get; init; }
}

/// <summary>How a player's raid ended and what they carry home.</summary>
/// <param name="Outcome">See <see cref="RaidOutcomes"/>.</param>
/// <param name="Items">
/// The carried items: the whole loadout after an extraction, only the Safe Pocket items after a lost raid (none after a
/// death whose body keeps them), what is left of the brought loadout and the Safe Pocket items after a server error.
/// </param>
public sealed record PlayerRaidEnd(string Outcome, IReadOnlyList<CarriedItem> Items)
{
    /// <summary>The experience the player earned in the raid, the extraction bonus included.</summary>
    public long Experience { get; init; }

    /// <summary>Seconds between the player's spawn and the end of their raid; zero when they never spawned.</summary>
    public double Seconds { get; init; }

    /// <summary>The goals of the player's quests that got further, as far as they keep it.</summary>
    public IReadOnlyList<QuestProgress> Quests { get; init; } = [];

    /// <summary>The ids of the texts of the Codex the player unlocked, which they keep however their raid ended.</summary>
    public IReadOnlyList<int> CodexTexts { get; init; } = [];

    /// <summary>What the raid counted for the player's statistics, however it ended.</summary>
    public IReadOnlyList<PlayerStat> Stats { get; init; } = [];

    /// <summary>What plugins add for their halves in Host, by plugin id (<see cref="Ares.Raid.World.Plugins.RaidPlugin.ResultFor"/>); null for nothing.</summary>
    public IReadOnlyDictionary<string, JsonElement>? Plugins { get; init; }
}
