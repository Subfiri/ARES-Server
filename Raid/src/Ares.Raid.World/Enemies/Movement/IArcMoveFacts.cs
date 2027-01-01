namespace Ares.Raid.World.Enemies.Movement;

/// <summary>What the choice of a giant's next move (<see cref="ArcMoveChoice"/>) asks of the raid.</summary>
internal interface IArcMoveFacts
{
    /// <summary>Whether its shield is up or its core is open.</summary>
    bool Guarded { get; }

    /// <summary>When a player stood on it last, by the raid clock in seconds; negative infinity for never.</summary>
    double TouchedAt { get; }

    /// <summary>How many other ARCs fight a player.</summary>
    /// <param name="target">The player's target component.</param>
    /// <returns>The number.</returns>
    int Crowd(ulong target);

    /// <summary>Whether nothing is between it and a player, whether it noticed them or not.</summary>
    /// <param name="target">The player's target component.</param>
    /// <returns>Whether it has a clear line to them; false for a player who is not there any more.</returns>
    bool ClearTo(ulong target);

    /// <summary>Where one of its attacks is.</summary>
    /// <param name="capabilityId">The capability.</param>
    /// <returns>The state.</returns>
    ArcAttackState StateOf(int capabilityId);
}

/// <summary>Where an attack of an ARC is.</summary>
internal enum ArcAttackState
{
    /// <summary>It cannot be used now: too few of its parts are left, another like it is not over, or the ARC has no such attack.</summary>
    Unusable,

    /// <summary>It could start.</summary>
    Ready,

    /// <summary>It winds up or goes on.</summary>
    Runs,

    /// <summary>It is over and winds down.</summary>
    Cools,
}

/// <summary>What an ARC that chooses its attacks among its moves has its abilities do.</summary>
/// <param name="CapabilityId">The attack that is to start as soon as it can; null for none.</param>
/// <param name="KeepsShieldDown">Whether its shield does not go up meanwhile.</param>
public readonly record struct ArcAttackChoice(int? CapabilityId, bool KeepsShieldDown);
