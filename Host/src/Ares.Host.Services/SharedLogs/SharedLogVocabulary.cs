using System.Collections.Frozen;
using System.Text.RegularExpressions;
using Ares.Common.Control;
using Ares.Structs.Game.Enemies;

namespace Ares.Host.Services.SharedLogs;

/// <summary>
/// The words a shared log may show from texts that can hold anything: what an operator typed, what a client sent, the
/// message of an error. They are the words of ARES's own commands, replies, routes and errors; every other word is hidden.
/// </summary>
internal static partial class SharedLogVocabulary
{
    // As long as a Steam build id.
    private const int LongestShownNumber = 8;

    private const string Words = """
        ability above absolute accept accepted accepts access account accounts acknowledge acknowledgement action activations active activity actor actors
        add added additional address admin advance advertise advertised after again against agent ahead alert alertness algorithm alive all allocation allow
        allowlist allows alone already also ambiguous ammunition amount amounts an ancestry and angular animation announced announcement announcements
        another antennas anticheat anyone api app appearance appearances appears application applies ar arc archetype archive arcs are area ares argument
        arguments armor around arrange array arrays arrived artifact as ascii ask asked asks asset assigned assignment at atomic attempts attributes
        audience audio augment auth authentication auto autoclaim auxiliary back backend backpack backward ban banned batch battle battlepass battlepasses
        be bearer become becomes been before belong belongs below bends between bind bit bits bitswap blackboard bleed block blocked blocker blockers blocks
        blunt body bone bonus bonuses bools both bottom bought bounce bound boundary bounds branch branches breached breaching break bricks brings broke broken
        buffer build built bunch bunches bunker buried bursts busy but button by byte bytes call calls can cancel cancelled cannon cannot canonical capability
        capacity carried carries carry case catalogue category cell chain challenge chances changed changes channel channels character characters charset
        chat check checksum city claim claims class classes cleanup clear client clients clip clips close closed closing code codec coded codex coin coins
        collision combat comes comma command commands community compensations complete completed completes completion component components compound
        compressed condition conf config configuration configured confirm conflict conflicting conflicts connected connection connections console consoles
        construction consume contain container contains content control controller cookie copy corner corners cosmetic cosmetics cost costs could count
        country crafting create created credential credentials critical crossplay ctrl cull culture currencies currency current cursor custom customization
        cycle cycles cyclic cycling dam damage data database datacenters datagram date days db dead deal death decryption deep deeply default defines
        degrees delete deleted delivering delivery delta departed dependencies deployment deserialization despawn despawned destination detail details
        device deviceid did different digits dir direct direction directory disconnected display dist distance distinct dns do docked docking docks document does done door doubles
        down downed downloaded dtls dumb duplicate duration dynamic each earlier early edges edit effect effects either elapsed element elements elevator
        eligible embark embedded emote empty emulation emulator enable enabled encoded encoding encrypted encryption end endian endpoint ends enemy engine
        enough entrance entries entry enum enums environment envoy equipment equipped error etag even event every exactly exceeded except exception
        executable exhausted exist existing exists expected expects expeditions experience expired exploit export exported exports expression external extract
        extracted extracting extraction failed failures fallback falling false faster feature feet fewer field fields file files fill fingerprint finish
        finite fire firearm fires firing first fit flag flags flare flies flying folder follow follows foot for form format forwarded found fragmented frame
        free fresh friend friends friendship frigate from front frozen ftue full function game gamedata gameplay gameserver gate gear get gets give given
        gives go goes got gracefully grant granted graph grenades grid ground group guid gun half handle hands handshake hardware harvester has hatch have
        head header heading heal healed healing health heartbeat height held hello help hex hide highest his history hit hold holding holds homing host http
        https hud hurt hurts hyphensice id ide identity idle ids if ignoring implemented import imported imports in inbox include incoming incompatible index
        infinite info initial initialization input install installed instance integer integers interaction interactive interval into invalid invariant
        inventory invite ip is issuer it item items its join joinable json jump keep keepalive key keys kill kind knee knockback known lacks landed landing lands
        language large larger last latest launch launched launcher launches lay layer layers layout leader leaderboard league least leave left leg length
        less let lethal letters level levels lifetime lift lifted lighting limit limited limiter limits line link linked list listed listening lists little live
        load loaded loadout loadouts loads local locale localizations localized log login logs lonewolf long longer look lookup loopback loot looting lost
        lower lowercase machine magnitude main make malformed manifest many map mapped marker mask mastery match matched matches matching matchmaking
        material materials maximum media member members membership menu merging mesh meshes message messages met metadata metres misplaced missiles missing
        mod mode model modifiers mods moment mongo mongodb more mortar most motd mountain move moved movement ms multi multipliers multiply must mute name
        named names natively navigation need needs negative negotiated neighbour nested nesting netspeed network never new next nick night no node nodes
        nominated non none normal normalized not nothing notification notifications now null number numbered numbers numeric oauth object objectives objects
        octree of off offer offers offline offset on onboarding once one online only open opened opens operation operations operator option optional optionally options
        or order origin other out outcome outer outgoing output outside over overflow overlap oversized overweight own owned owner owns package packed
        packet packets padding page paid parameter parameters parent part participants parts party pass passage password passwords past patch path pattern
        paused pawn payload payment peer pending per percent period periodic permission persisted persistent phase physics pick pickup piece pieces pioneer
        pivot place placement placements places plain platform platforms playable played player players playing playtest pocket point points polling polygon
        polygons pool pools port ports position positive possessed possession post power powers prediction preferred prefixed prelude presence prevention
        previous price prices private probe product profile profiles projectile projectiles projects proof property protobuf provider proximity proxy public
        purchase purpose push pushes put quantity quantized quaternion query quests queue queued quick quoted radius raid raider raiders raids range rank ranks
        rate reachable reached reaches reactions read readable reader readiness ready reason receipt receive received recently recipe recipients reconcile
        record recursive reference referenced references refresh refund region rejected release reliable remaining remove removed rename renamed reopen
        reopened repair repeated replace replaced replay replicated replication replied reply report request requested requests required requires reroll
        reservation reserved reset resistance resolve response restart restarting restock restocked restocks restricted restrictions result retransmission retry
        revision revive revived revoked reward rewards right riven role room rooms root roots rotation round rounds route routed routes routing row rows rpc
        rtcp rtp run running runs safe same sample save scenario scenarios schema scopes scrap scrappy screen script searching seasonal seconds secret
        section see seen select selected selection selections selects self send sender sending sent separated sequence serialized serializer served server
        service session set setting settings settlement several sha shape shapes share shared shares shells shield shields shift ship shipped shoot show shows
        sign signature signed since sits size skill skills skin skip slot slowdown social something sound source spaceport spaces sparse spawn spawned
        spawner spawners spend spent split spot squad squads srtp ssrc stable stably stack stacks stand standing stands start started starter starting
        starts stash state stateful stateless states static station stations stats status stay stays steam step still stock stop stopping store stored
        straight stream streamer string strings struct structs structure stun stuns stylesubcommands subject subobject subobjects subscribe such support supported surface
        surrender switch sync synced tab table tables tag tags take taken takes target targeting targets technical telemetry teleport teleporting tenancy
        term terminal termination terminator text texts than that the their them then there these they third thirdparty this those through thruster tick
        ticket tides tier tiers tile time timed times timestamp title to toggles token tokens too took total trader traffic trail trailing transaction
        transactions transform trap travel tree triangle triangles true truncated try turn tweakables twice two type types unavailable unban unbanned
        unbreakable unclosed undefined underscores unexpected unimplemented unique unknown unless unlimited unlock unlocks unmapped unordered unreliable
        unreliably unsupported unterminated until up update updated updates upgrade upgrades uptime uri url urlencoded usable usage use used user userid
        using utc utf valid value values vanish vanished variant vc vector vectors velocity verified version vertices video view viewport visibility
        visible voice wait waiting walk wallet warning was way ways weapon wear welcome went were what when where whether which while who whole width window wire
        with within without won word words work workshop world would wrapper wreck wrecked write writes written wrong ws www yaw yet your zero zones
        ammo animations anybrain areas assets attack attacks augments beacons bodies boolean bull burst capsules carryable carryables carrying cells contents
        curve defaults definitions distant dodge emotes emperor explosions firearms flames gadgets grappling groups harvesters heavy impacts including
        indoor infos interact interest ladder landings limiters logic melee mines models paths ping population poses quality quilkin rams recovery
        recycling repairs rolls rules rush salvage snap spline spread sprint storm streaming tagged volumes walkers weapons
        """;

    private static readonly FrozenSet<string> s_words = Words.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
        .Concat(SharedLogFields.All.SelectMany(field => field.Split('_')))
        .Concat(AdminApi.Commands.SelectMany(command => command.Split('-')))
        .Concat(Arcs.All.Select(arc => arc.Name))
        .Concat(AdminApi.DamageTypes)
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether <paramref name="token"/> says nothing about a person: words of ARES (also joined, as in <c>player_not_found</c>
    /// or <c>PlayerController</c>), a short number, a game object's handle (<c>12x3e</c>), a technical name of the game's
    /// (<c>DA_Item_Bandage</c>, <c>/Game/Maps/Dam</c>) or the full name of a class of ARES.
    /// </summary>
    internal static bool IsKnown(string token) => IsWord(token) || (token.Length == 1 && char.IsAsciiLetterOrDigit(token[0])) || HandlePattern().IsMatch(token)
        || NumberPattern().IsMatch(token) || AssetPattern().IsMatch(token) || IsJoinedOfWords(token);

    /// <summary>Whether <paramref name="token"/> is one plain word of ARES, a number or a handle, which a server text may well hold.</summary>
    internal static bool IsPlain(string token) => IsWord(token) || HandlePattern().IsMatch(token) || token.All(char.IsAsciiDigit);

    private static bool IsWord(string token) => s_words.Contains(token);

    // Four numbers in one token may be an address. A single letter counts on its own only (x-www-form, player's), or a name
    // such as J4n3 would pass.
    private static bool IsJoinedOfWords(string token) => token.Count(char.IsAsciiDigit) <= LongestShownNumber && NumbersPattern().Count(token) < 4
        && token.Split('_', '-', '.', '\'').All(word => word.Length < 2 ? word.All(char.IsAsciiLetterOrDigit)
            : NumberPattern().IsMatch(word) || PartPattern().Matches(word).All(part => IsWord(part.Value) || part.Value.All(char.IsAsciiDigit)));

    // A game object's handle or a bit field: 12x3e, 0x1a.
    [GeneratedRegex(@"^\d{1,5}x[0-9a-f]{1,8}\z")]
    private static partial Regex HandlePattern();

    // Also with its unit, as a count (x2), or as a version of a route (v1).
    [GeneratedRegex(@"^(?:\d{1,8}(?:\.\d+)?(?:s|m|cm|ms)?|[vx]\d{1,4})\z")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^(?:(?:DA|BP|SM|ID)_[A-Za-z0-9]+_[A-Za-z0-9_]+|(?:/Temp)?/Game/[A-Za-z0-9_/.-]+|Ares\.(?:[A-Za-z0-9]+\.)+[A-Za-z0-9]+)\z")]
    private static partial Regex AssetPattern();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumbersPattern();

    // The parts of a joined word: a run of capitals, a word, a number, or one other character.
    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+|[^A-Za-z0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex PartPattern();
}
