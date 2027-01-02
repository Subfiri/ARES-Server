using System.Diagnostics;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>Turns an ARC's file into its profile, refusing sections that do not go together and values out of range.</summary>
internal static class ArcProfileContent
{
    /// <summary>Checks an ARC's file.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="document">Its file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcProfile Profile(ArcClass arc, ArcDocument document, Func<string, AresContentException> invalid)
    {
        if (document.Problem is { } misfit)
        {
            throw invalid($"{arc.Name} {misfit}");
        }

        return new ArcProfile
        {
            Movement = Movement(arc, arc.Name, document, invalid),
            Pounce = document.Pounce is { } pounce ? ArcCrawlingContent.Pounce(arc.Name, pounce, invalid) : null,
            Shooting = document.Shooting is { } shooting ? ArcShootingContent.Profile(arc.Name, shooting, invalid) : null,
            Flame = document.Flame is { } flame ? ArcFlameContent.Profile(arc.Name, flame, invalid) : null,
            Ram = document.Ram is { } ram ? ArcRollingContent.Ram(arc.Name, ram, document.Walking, invalid) : null,
            SelfDestruct = document.SelfDestruct is { } selfDestruct ? ArcRollingContent.SelfDestruct(arc.Name, selfDestruct, invalid) : null,
            Reinforcement = document.Reinforcement is { } reinforcement ? ArcReinforcementContent.Profile(arc, reinforcement, invalid) : null,
            Backup = document.Backup is { } backup ? ArcReinforcementContent.Backup(arc, backup, invalid) : null,
            BodyHits = document.BodyHits is { } hits ? ArcBodyHitContent.Profile(arc.Name, hits, invalid) : null,
            Shotgun = document.Shotgun is { } shotgun ? ArcShotgunContent.Profile(arc.Name, shotgun, invalid) : null,
            Shrapnel = document.Shrapnel is { } shrapnel ? ArcShrapnelContent.Profile(arc.Name, shrapnel, invalid) : null,
            Barrage = document.Barrage is { } barrage ? ArcBarrageContent.Profile(arc, barrage, invalid) : null,
            Shockwaves = document.Shockwaves is { } shockwaves ? ArcAttackContent.Shockwaves(arc.Name, shockwaves, invalid) : [],
            Jump = document.Jump is { } jump ? ArcAttackContent.Jump(arc.Name, jump, invalid) : null,
            Lasers = document.Lasers is { } lasers ? ArcLaserContent.Profile(arc, lasers, invalid) : null,
            Shield = document.Shield is { } shield ? ArcShieldContent.Profile(arc, shield, invalid) : null,
            ReactiveShield = document.ReactiveShield is { } reactive ? ArcShieldContent.Reactive(arc, reactive, invalid) : null,
            Stomp = document.Stomp is { } stomp ? ArcAttackContent.Stomp(arc.Name, stomp, invalid) : null,
            Trample = document.Trample is { } trample ? ArcAttackContent.Trample(arc.Name, trample, invalid) : null,
            ThrowOff = document.ThrowOff is { } throwOff ? ArcThrowOffContent.Profile(arc, throwOff, document.Walking, invalid) : null,
            Hazards = document.Hazards is { } hazards ? ArcHazardContent.Profile(arc.Name, hazards, invalid) : null,
            Staggers = document.Staggers is { } staggers ? ArcStaggerContent.Profile(arc.Name, staggers, invalid) : [],
            Awareness = ArcAwarenessContent.Profile(arc.Name, document.Awareness, invalid),
            Damage = ArcDamageContent.Profile(arc.Name, document.Damage, invalid),
        };
    }

    private static IArcMovement Movement(ArcClass arc, string name, ArcDocument document, Func<string, AresContentException> invalid) => document switch
    {
        { Movement: { } flying } => ArcContent.Movement(name, flying, invalid),
        { Rolling: { } rolling } => ArcRollingContent.Rolling(name, rolling, invalid),
        { Standing: { } standing } => ArcStandingContent.Profile(name, standing, invalid),
        { Crawling: { } crawling } => ArcCrawlingContent.Crawling(name, crawling, invalid),
        { Walking: { } walking } => ArcWalkingContent.Profile(name, walking, invalid),
        { Floating: { } floating } when floating.Ferry is null == arc.Docking is null => ArcFloatingContent.Profile(name, floating, invalid),
        { Floating: not null } => throw invalid(arc.Docking is null ? $"{name} floating: only an ARC that docks can have ferry" : $"{name} floating needs ferry"),
        _ => throw new UnreachableException($"{name} has no way to move"),
    };
}
