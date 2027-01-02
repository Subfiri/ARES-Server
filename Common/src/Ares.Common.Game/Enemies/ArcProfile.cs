namespace Ares.Common.Game.Enemies;

/// <summary>How one ARC moves, perceives, takes damage and fights, for what the game data does not hold: its file in the ARES content.</summary>
public sealed record ArcProfile
{
    /// <summary>How it moves; null where it cannot, so that it does not spawn there.</summary>
    public required IArcMovement? Movement { get; init; }

    /// <summary>How it perceives players.</summary>
    public required ArcAwarenessProfile Awareness { get; init; }

    /// <summary>How it takes damage beyond the rules every ARC shares.</summary>
    public required ArcDamageProfile Damage { get; init; }

    /// <summary>When and how it fires its weapon, or null for an ARC without a gun.</summary>
    public ArcShootingProfile? Shooting { get; init; }

    /// <summary>Its barrage, or null for an ARC that does not shell the ground.</summary>
    public ArcBarrageProfile? Barrage { get; init; }

    /// <summary>When and how it uses its flamethrower, or null for an ARC without one.</summary>
    public ArcFlameProfile? Flame { get; init; }

    /// <summary>When and how it jumps at its target and holds on to it, or null for an ARC that does not.</summary>
    public ArcPounceProfile? Pounce { get; init; }

    /// <summary>When and how fast it charges at its target, or null for an ARC that does not.</summary>
    public ArcRamProfile? Ram { get; init; }

    /// <summary>When it blows itself up, or null for an ARC that does not.</summary>
    public ArcSelfDestructProfile? SelfDestruct { get; init; }

    /// <summary>How it scans, alerts and calls others in, or null for an ARC that does not.</summary>
    public ArcReinforcementProfile? Reinforcement { get; init; }

    /// <summary>When it calls which others to its side while it fights, or null for an ARC that does not.</summary>
    public ArcBackupProfile? Backup { get; init; }

    /// <summary>That its body and legs hurt players they run into, or null for an ARC whose do not.</summary>
    public ArcBodyHitProfile? BodyHits { get; init; }

    /// <summary>When it fires the shotgun it has next to its gun, or null for an ARC without one.</summary>
    public ArcShotgunProfile? Shotgun { get; init; }

    /// <summary>When it throws shrapnel around itself, or null for an ARC that does not.</summary>
    public ArcShrapnelProfile? Shrapnel { get; init; }

    /// <summary>When it lets out which shockwave around itself; none for an ARC that starts none for a target.</summary>
    public IReadOnlyList<ArcShockwaveProfile> Shockwaves { get; init; } = [];

    /// <summary>When it jumps, or null for an ARC that does not.</summary>
    public ArcJumpProfile? Jump { get; init; }

    /// <summary>When it fires which of its lasers, or null for an ARC without any.</summary>
    public ArcLaserProfile? Lasers { get; init; }

    /// <summary>When it stomps, or null for an ARC that does not.</summary>
    public ArcStompProfile? Stomp { get; init; }

    /// <summary>How its feet hurt players near them, or null for an ARC whose feet do not.</summary>
    public ArcTrampleProfile? Trample { get; init; }

    /// <summary>When it throws players off who stand on it, or null for an ARC that does not.</summary>
    public ArcThrowOffProfile? ThrowOff { get; init; }

    /// <summary>What makes it stagger, the first that fits a part that breaks; none for an ARC that does not.</summary>
    public IReadOnlyList<ArcStaggerProfile> Staggers { get; init; } = [];

    /// <summary>When it puts up its shield, or null for an ARC without one.</summary>
    public ArcShieldProfile? Shield { get; init; }

    /// <summary>How its shield works that goes up by itself, or null for an ARC without one.</summary>
    public ArcReactiveShieldProfile? ReactiveShield { get; init; }

    /// <summary>When it uses its mines, lightning trails, shock and hot hull, or null for an ARC without them.</summary>
    public ArcHazardProfile? Hazards { get; init; }

    /// <summary>How it flies, or null for an ARC that moves some other way.</summary>
    public ArcMovementProfile? Flight => Movement as ArcMovementProfile;
}
