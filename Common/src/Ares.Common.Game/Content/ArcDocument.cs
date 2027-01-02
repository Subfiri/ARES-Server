using System.Text.Json.Serialization;

namespace Ares.Common.Game.Content;

/// <summary>
/// One ARC's file in the content folder's <c>arcs</c> folder, named after the ARC: one way to move and at least one thing
/// it does to players, in the combinations <see cref="Problem"/> allows.
/// </summary>
/// <param name="Awareness">How it perceives players.</param>
/// <param name="Damage">How it takes damage beyond the rules every ARC shares.</param>
/// <param name="Movement">How it flies, for a flying ARC.</param>
/// <param name="Shooting">When and how it fires its weapon, for an ARC with a gun.</param>
/// <param name="Rolling">How it rolls, for a rolling ARC.</param>
/// <param name="Standing">How it turns its gun, for an ARC that stands where it spawned.</param>
/// <param name="Crawling">How it crawls or hovers over the ground, for an ARC that does; one that crawls can wait under ceilings.</param>
/// <param name="Walking">How it walks on its legs, for an ARC that does.</param>
/// <param name="Pounce">How it jumps at its target and holds on to it, for a crawling ARC.</param>
/// <param name="Ram">When and how fast it charges at its target, for a rolling or walking ARC that does.</param>
/// <param name="SelfDestruct">When it blows itself up, for an ARC that does.</param>
/// <param name="Flame">When and how it uses its flamethrower, for an ARC that has one instead of a gun.</param>
/// <param name="Reinforcement">How it scans, alerts and calls others in, for a flying ARC without a weapon.</param>
/// <param name="Shrapnel">When it throws shrapnel around itself, for an ARC that does.</param>
/// <param name="Shockwaves">When it lets out which shockwave around itself, for an ARC that does.</param>
/// <param name="Jump">When it jumps, for a walking ARC that does.</param>
/// <param name="Backup">When it calls which others to its side while it fights, for an ARC that does.</param>
/// <param name="Trample">How its feet hurt players near them, for a giant that walks.</param>
/// <param name="Shotgun">When it fires the shotgun it has next to its gun, for an ARC with one.</param>
/// <param name="BodyHits">That its body hurts players it runs into, for a walking ARC whose does.</param>
/// <param name="Stomp">When it stomps, for a giant that walks.</param>
/// <param name="ThrowOff">When it throws players off who stand on it, for an ARC that does.</param>
/// <param name="Staggers">Which parts make it stagger when they break, for an ARC that does.</param>
/// <param name="Lasers">When it fires which of its lasers, for an ARC with any.</param>
/// <param name="Shield">When it puts up its shield, for an ARC with one.</param>
/// <param name="Barrage">Its barrage, for a standing ARC that shells the ground instead of shooting at a target.</param>
/// <param name="ReactiveShield">How its shield works, for an ARC with one that goes up by itself.</param>
/// <param name="Floating">How it floats and lands, for an ARC that does.</param>
/// <param name="Hazards">When it uses its mines, lightning trails, shock and hot hull, for an ARC that floats.</param>
internal sealed record ArcDocument(
    [property: JsonPropertyName("awareness")] ArcAwarenessDocument Awareness,
    [property: JsonPropertyName("damage")] ArcDamageProfileDocument Damage,
    [property: JsonPropertyName("movement")] ArcMovementDocument? Movement = null,
    [property: JsonPropertyName("shooting")] ArcShootingDocument? Shooting = null,
    [property: JsonPropertyName("rolling")] ArcRollingDocument? Rolling = null,
    [property: JsonPropertyName("standing")] ArcStandingDocument? Standing = null,
    [property: JsonPropertyName("crawling")] ArcCrawlingDocument? Crawling = null,
    [property: JsonPropertyName("walking")] ArcWalkingDocument? Walking = null,
    [property: JsonPropertyName("pounce")] ArcPounceDocument? Pounce = null,
    [property: JsonPropertyName("ram")] ArcRamDocument? Ram = null,
    [property: JsonPropertyName("selfDestruct")] ArcSelfDestructDocument? SelfDestruct = null,
    [property: JsonPropertyName("flame")] ArcFlameDocument? Flame = null,
    [property: JsonPropertyName("reinforcement")] ArcReinforcementDocument? Reinforcement = null,
    [property: JsonPropertyName("shrapnel")] ArcShrapnelDocument? Shrapnel = null,
    [property: JsonPropertyName("shockwaves")] IReadOnlyList<ArcShockwaveDocument>? Shockwaves = null,
    [property: JsonPropertyName("jump")] ArcJumpDocument? Jump = null,
    [property: JsonPropertyName("backup")] ArcBackupDocument? Backup = null,
    [property: JsonPropertyName("trample")] ArcTrampleDocument? Trample = null,
    [property: JsonPropertyName("shotgun")] ArcShotgunDocument? Shotgun = null,
    [property: JsonPropertyName("bodyHits")] ArcBodyHitDocument? BodyHits = null,
    [property: JsonPropertyName("stomp")] ArcStompDocument? Stomp = null,
    [property: JsonPropertyName("throwOff")] ArcThrowOffDocument? ThrowOff = null,
    [property: JsonPropertyName("staggers")] IReadOnlyList<ArcStaggerDocument>? Staggers = null,
    [property: JsonPropertyName("lasers")] ArcLaserDocument? Lasers = null,
    [property: JsonPropertyName("shield")] ArcShieldDocument? Shield = null,
    [property: JsonPropertyName("barrage")] ArcBarrageDocument? Barrage = null,
    [property: JsonPropertyName("reactiveShield")] ArcReactiveShieldDocument? ReactiveShield = null,
    [property: JsonPropertyName("floating")] ArcFloatingDocument? Floating = null,
    [property: JsonPropertyName("hazards")] ArcHazardDocument? Hazards = null)
{
    /// <summary>What is wrong with the sections it has, or null when they go together.</summary>
    [JsonIgnore]
    public string? Problem => this switch
    {
        _ when Ways != 1 => "needs exactly one of movement, rolling, standing, crawling, walking and floating",
        { Floating: null, Hazards: not null } or { Floating: not null, Hazards: null } => "has one of floating and hazards, which need each other",
        { Floating: not null } and ({ Shooting: not null } or { Flame: not null } or { SelfDestruct: not null } or { Shockwaves: not null }) => "has floating, which goes with no weapon but hazards",
        { Floating: not null, Pounce: null, Ram: null, Shrapnel: null, Jump: null, Stomp: null, Trample: null, Barrage: null, Reinforcement: null, Lasers: null, BodyHits: null, Staggers: null } => null,
        { Pounce: not null, Crawling: null } => "has pounce, which needs crawling",
        { Crawling: not null } and ({ Flame: not null } or { SelfDestruct: not null } or { Reinforcement: not null }) => "has crawling, which goes with no weapon but pounce, shrapnel and shooting",
        { Crawling.Skirmish: null, Shooting: not null } => "has crawling with shooting, which needs a skirmish",
        { Crawling.Skirmish: not null, Shooting: null } => "has a skirmish, which needs shooting",
        { Crawling: not null, Shooting: not null } and ({ Pounce: not null } or { Shrapnel: not null }) => "has shooting and another weapon, but an ARC uses one",
        { Barrage: not null } and ({ Standing: null } or { Shooting: not null }) => "has barrage, which needs standing and goes with no shooting",
        { Shooting: null, Flame: null, SelfDestruct: null, Reinforcement: null, Pounce: null, Ram: null, Shrapnel: null, Shockwaves: null, Jump: null, Stomp: null, Trample: null, Barrage: null } =>
            "needs shooting, flame, ram, selfDestruct, reinforcement, pounce, shrapnel, shockwaves, jump, stomp, trample or barrage",
        { Walking.Trained: true } and ({ Stomp: not null } or { Trample: not null }) => "has walking with trained, which goes with neither stomp nor trample",
        { Jump: not null, Walking: null } => "has jump, which needs walking",
        { Stomp: not null, Walking: null } => "has stomp, which needs walking",
        { Lasers: not null, Shooting: null } or { Lasers: not null, Movement: null, Walking: null } or { Lasers: not null, Walking.Head: null } =>
            "has lasers, which need shooting, and movement or walking with a head",
        { Trample: not null, Walking: null } => "has trample, which needs walking",
        { Shooting: not null, Flame: not null } => "has both shooting and flame, but an ARC uses one weapon",
        { BodyHits: not null, Walking: null } => "has bodyHits, which need walking",
        { Staggers: not null, Walking: null } => "has staggers, which need walking",
        { Shotgun: not null, Shooting: null } => "has shotgun, which needs shooting",
        { Shrapnel: not null, Crawling: null } => "has shrapnel, which needs crawling",
        { Shrapnel: not null, Pounce: not null } => "has both pounce and shrapnel, but an ARC uses one weapon",
        { Reinforcement: not null, Movement: null } => "has reinforcement, which needs movement",
        { Reinforcement: not null } and ({ Shooting: not null } or { Flame: not null } or { SelfDestruct: not null }) => "has reinforcement, which goes with no weapon",
        { SelfDestruct.Leap: not null, Rolling: null } => "has a selfDestruct with a leap, which needs rolling",
        { Ram: not null, Rolling: null, Walking: null } => "has ram, which needs rolling or walking",
        { Ram.Gait: null, Rolling: not null } => "has ram without a gait",
        { Ram.Gait: not null, Rolling: null } or { Ram.AwayDistance: > 0, Rolling: null } => "has ram with a gait or awayDistance, which need rolling",
        { Standing: not null, Shooting: null, Barrage: null } => "has standing, which needs shooting or barrage",
        _ => null,
    };

    // How many ways to move it names.
    private int Ways => (Movement is null ? 0 : 1) + (Rolling is null ? 0 : 1) + (Standing is null ? 0 : 1) + (Crawling is null ? 0 : 1) + (Walking is null ? 0 : 1)
        + (Floating is null ? 0 : 1);
}
