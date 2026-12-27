using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>One of the lasers an ARC chooses from (<see cref="ArcLasers"/>).</summary>
/// <param name="laser">The laser (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="choice">When the ARC fires it.</param>
/// <param name="body">The players' bodies.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcLaserOption(ArcLaser laser, ArcAbility ability, ArcLaserChoice choice, ArcTargetBody body, ArcCapabilitySequence sequence, ArcFireLog log)
{
    /// <summary>The laser.</summary>
    public ArcLaser Laser => laser;

    /// <summary>When the ARC fires it.</summary>
    public ArcLaserChoice Choice => choice;

    /// <summary>The state machine clients follow.</summary>
    public ArcAbilityRun Run { get; } = new(ability, laser.WindUpSeconds, laser.WindDownSeconds, sequence, log) { StaysDecided = true };

    /// <summary>Its beam.</summary>
    public ArcLaserBeam Beam { get; } = new(laser, body);

    /// <summary>When it last ran, on the raid clock; negative infinity when it never did.</summary>
    public double UsedAt { get; set; } = double.NegativeInfinity;

    /// <summary>Whether enough of its parts are left.</summary>
    /// <param name="health">The health of the ARC's parts.</param>
    /// <returns>True for one that can fire.</returns>
    public bool Works(IReadOnlyList<double> health) => ArcCapabilityRules.Works(laser.PartIds, laser.RequiredIntactness, health);
}
