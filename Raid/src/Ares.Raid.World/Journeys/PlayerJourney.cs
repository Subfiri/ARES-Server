using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Journeys;

/// <summary>An ARC as a journey names it.</summary>
/// <param name="Index">Its index in the raid.</param>
/// <param name="AssetId">Asset id of its enemy type.</param>
internal readonly record struct JourneyArc(int Index, long AssetId);

/// <summary>Where a raider was at a time.</summary>
/// <param name="At">World time, in seconds.</param>
/// <param name="Player">User id of the raider.</param>
/// <param name="Location">The character's capsule centre.</param>
/// <param name="Forward">Where the character faced, level.</param>
/// <param name="Relation">Who the raider is to the player whose journey it is.</param>
internal sealed record JourneyPlace(double At, long Player, Vector3D Location, Vector3D Forward, JourneyRelation Relation);

/// <summary>A character's shield after a hit.</summary>
/// <param name="Health">Its health.</param>
/// <param name="Lost">The health the hit took from it.</param>
/// <param name="Mitigated">The damage to the character it took off.</param>
/// <param name="MaxHealth">Its health when full.</param>
/// <param name="AssetId">Asset id of the shield item; 0 without one.</param>
internal readonly record struct JourneyShield(double Health, double Lost, double Mitigated, double MaxHealth, long AssetId);

/// <summary>A hit a raider took, or a heal, whose health lost is negative.</summary>
/// <param name="At">World time, in seconds.</param>
/// <param name="Arc">The ARC that dealt it; null when none did.</param>
/// <param name="By">User id of the raider who dealt it, the one hurt included; null when an ARC did.</param>
/// <param name="Victim">User id of the raider hurt.</param>
/// <param name="Impact">Where it landed.</param>
/// <param name="Origin">Where it came from.</param>
/// <param name="Damage">Its damage before the shield took anything off.</param>
/// <param name="HealthLost">The health the raider lost.</param>
/// <param name="Health">The raider's health after it.</param>
/// <param name="MaxHealth">The raider's health when full.</param>
/// <param name="Shield">The raider's shield after it.</param>
/// <param name="ItemAssetId">Asset id of the item it was dealt with; 0 for none known.</param>
/// <param name="Before">The raider's life state before it.</param>
/// <param name="After">The raider's life state after it.</param>
/// <param name="ByStatus">The life state of who dealt it.</param>
internal sealed record JourneyHit(double At, JourneyArc? Arc, long? By, long Victim, Vector3D Impact, Vector3D Origin, double Damage, double HealthLost,
    double Health, double MaxHealth, JourneyShield Shield, long ItemAssetId, PlayerStateStatus Before, PlayerStateStatus After, PlayerStateStatus ByStatus);

/// <summary>A hit the player dealt to an ARC.</summary>
/// <param name="At">World time, in seconds.</param>
/// <param name="Arc">The ARC.</param>
/// <param name="Impact">Where the ARC was.</param>
/// <param name="Origin">Where the player was.</param>
/// <param name="Damage">The health its frame lost.</param>
/// <param name="Destroyed">Whether it destroyed the ARC.</param>
/// <param name="ItemAssetId">Asset id of the item it was dealt with; 0 for none known.</param>
internal sealed record JourneyArcHit(double At, JourneyArc Arc, Vector3D Impact, Vector3D Origin, double Damage, bool Destroyed, long ItemAssetId);

/// <summary>What the player did at an extraction point.</summary>
/// <param name="At">World time, in seconds.</param>
/// <param name="Event">What they did.</param>
/// <param name="TitleKey">The extraction point's name, as its key in their string table.</param>
/// <param name="Location">Where the extraction point is.</param>
/// <param name="With">User ids of the others who left with it.</param>
internal sealed record JourneyExtraction(double At, ExtractionPointEvent Event, string TitleKey, Vector3D Location, IReadOnlyList<long> With);

/// <summary>An item the player took.</summary>
/// <param name="At">World time, in seconds.</param>
/// <param name="AssetId">Asset id of the item.</param>
/// <param name="Id">Id of the stack.</param>
/// <param name="Amount">How many they took.</param>
/// <param name="Location">Where they took it.</param>
internal sealed record JourneyLoot(double At, long AssetId, Guid Id, int Amount, Vector3D Location);

/// <summary>A revive the player gave or got.</summary>
/// <param name="At">World time, in seconds.</param>
/// <param name="Revived">User id of the raider who got up.</param>
/// <param name="Reviver">User id of the raider who helped them.</param>
/// <param name="ItemAssetId">Asset id of the item used; 0 for none.</param>
/// <param name="Location">Where the revived raider was.</param>
internal sealed record JourneyRevive(double At, long Revived, long Reviver, long ItemAssetId, Vector3D Location);

/// <summary>The player's death.</summary>
/// <param name="At">World time, in seconds.</param>
/// <param name="Location">Where they died.</param>
/// <param name="Killer">User id of the raider who killed them; null when none did.</param>
internal sealed record JourneyDeath(double At, Vector3D Location, long? Killer);

/// <summary>A raider who left the raid the player's way.</summary>
/// <param name="Player">User id.</param>
/// <param name="Health">The share of their health they had left, 0 to 1; 0 when downed.</param>
internal readonly record struct JourneySurvivor(long Player, double Health);

/// <summary>
/// A player's way through the raid and what happened to them on it, which the raid notes for the end-of-round screen. Each kind of
/// entry is kept up to a limit; later ones are left out. Used on the raid's game loop only.
/// </summary>
internal sealed class PlayerJourney
{
    /// <summary>
    /// Most entries of a kind. ARES's own limit, far above what a raid brings, so that a long fight cannot fill the memory or
    /// take longer to send than the client waits.
    /// </summary>
    public const int Capacity = 1024;

    private readonly List<JourneyPlace> _places = [];
    private readonly List<JourneyPlace> _others = [];
    private readonly List<JourneyHit> _hits = [];
    private readonly List<JourneyArcHit> _arcHits = [];
    private readonly List<JourneyExtraction> _extractions = [];
    private readonly List<JourneyLoot> _loot = [];
    private readonly List<JourneyRevive> _revives = [];
    private double _placeDue = double.NegativeInfinity;

    /// <summary>The player's places, oldest first.</summary>
    public IReadOnlyList<JourneyPlace> Places => _places;

    /// <summary>The places of the raiders close to the player, oldest first; they have a limit of their own, so that they never shorten the player's way.</summary>
    public IReadOnlyList<JourneyPlace> Others => _others;

    /// <summary>The hits and heals the player took, and the hits they dealt to raiders, oldest first.</summary>
    public IReadOnlyList<JourneyHit> Hits => _hits;

    /// <summary>The hits the player dealt to ARCs, oldest first.</summary>
    public IReadOnlyList<JourneyArcHit> ArcHits => _arcHits;

    /// <summary>What the player did at extraction points, oldest first.</summary>
    public IReadOnlyList<JourneyExtraction> Extractions => _extractions;

    /// <summary>The items the player took, oldest first.</summary>
    public IReadOnlyList<JourneyLoot> Loot => _loot;

    /// <summary>The revives the player gave and got, oldest first.</summary>
    public IReadOnlyList<JourneyRevive> Revives => _revives;

    /// <summary>The player and those who left the raid through the same extraction point; empty unless they extracted.</summary>
    public IReadOnlyList<JourneySurvivor> Survivors { get; private set; } = [];

    /// <summary>The player's death; null while they live.</summary>
    public JourneyDeath? Death { get; private set; }

    /// <summary>The hit that downed the player, or killed them outright; null while they are up, and when nobody dealt one.</summary>
    public JourneyHit? DownedBy { get; private set; }

    /// <summary>Whether the player's place is to be noted now, which it is every <see cref="JourneyProtocol.PlaceSeconds"/>.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True once per interval, first when asked for the first time.</returns>
    public bool PlaceDue(double now)
    {
        if (now < _placeDue)
        {
            return false;
        }

        // Ticks come a little late, which must not add up.
        _placeDue = now - _placeDue < JourneyProtocol.PlaceSeconds ? _placeDue + JourneyProtocol.PlaceSeconds : now + JourneyProtocol.PlaceSeconds;
        return true;
    }

    /// <summary>Notes a place of the player or of a raider close to them.</summary>
    /// <param name="place">The place.</param>
    public void Add(JourneyPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        Keep(place.Relation == JourneyRelation.Self ? _places : _others, place);
    }

    /// <summary>Notes a hit or heal the player took, or a hit they dealt to a raider.</summary>
    /// <param name="hit">The hit.</param>
    /// <param name="own">Whether the player took it.</param>
    public void Add(JourneyHit hit, bool own)
    {
        ArgumentNullException.ThrowIfNull(hit);
        Keep(_hits, hit);
        if (own && hit.After != hit.Before)
        {
            DownedBy = hit;
        }
    }

    /// <summary>Notes a hit the player dealt to an ARC.</summary>
    /// <param name="hit">The hit.</param>
    public void Add(JourneyArcHit hit) => Keep(_arcHits, hit);

    /// <summary>Notes an item the player took.</summary>
    /// <param name="loot">The item.</param>
    public void Add(JourneyLoot loot) => Keep(_loot, loot);

    /// <summary>Notes a revive the player gave or got.</summary>
    /// <param name="revive">The revive.</param>
    public void Add(JourneyRevive revive) => Keep(_revives, revive);

    /// <summary>Notes what the player did at an extraction point.</summary>
    /// <param name="extraction">What they did.</param>
    public void Add(JourneyExtraction extraction) => Keep(_extractions, extraction);

    /// <summary>The player left the raid.</summary>
    /// <param name="survivors">The player and those who left with them.</param>
    public void Leave(IReadOnlyList<JourneySurvivor> survivors) => Survivors = survivors;

    /// <summary>The player got up again: what downed them no longer counts.</summary>
    public void GotUp() => DownedBy = null;

    /// <summary>The player died.</summary>
    /// <param name="death">The death.</param>
    public void Die(JourneyDeath death) => Death = death;

    private static void Keep<T>(List<T> entries, T entry)
    {
        if (entries.Count < Capacity)
        {
            entries.Add(entry);
        }
    }
}
