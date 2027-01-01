using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;

namespace Ares.Raid.World.Enemies;

/// <summary>What the giants that choose their attacks among their moves (<see cref="ArcMoveChoice"/>) know of the raid.</summary>
public sealed partial class WorldArcs
{
    /// <summary>The move or attack a giant is on that chooses among them.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its name in the game data; null for none, and for an ARC that does not choose that way.</returns>
    public string? MoveOf(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Ground is ArcWalking { Choice: { } choice } ? choice.Doing : null;
    }

    // What a giant has its abilities do; null for an ARC whose abilities start by themselves.
    private static ArcAttackChoice? ChoiceOf(ArcMotion motion) => motion.Ground is ArcWalking { Choice: { } choice } ? choice.Attack : null;

    private sealed class MoveFacts(WorldArcs raid, WorldArc arc, ArcMotion motion) : IArcMoveFacts
    {
        // How far above a player's feet it aims, in centimetres.
        private const double ChestHeight = 90;

        public bool Guarded => CoreOpens(motion) || motion.Shield is { View.Up: true };

        public double TouchedAt => motion.ThrowingOff?.TouchedAt ?? double.NegativeInfinity;

        public int Crowd(ulong target)
        {
            int others = 0;
            for (int index = 0; index < raid._arcs.Count; index++)
            {
                others += index != arc.Index && !raid.Gone(index) && raid._motions[index].Senses is { Perception: { Alertness: Structs.Game.Enemies.ArcAiState.Combat } seen } && seen.Target == target ? 1 : 0;
            }

            return others;
        }

        public bool ClearTo(ulong target)
        {
            return target != 0 && motion.Ground is { Sight.Eye: var eye } && (raid.Players?.Invoke() ?? [])
                .Any(player => player.Target == target && raid.Lines.Clearness(eye, player.Location with { Z = player.Location.Z + ChestHeight }, 0) > 0);
        }

        public ArcAttackState StateOf(int capabilityId)
        {
            IReadOnlyList<double> health = motion.Health?.Health ?? [];
            foreach (IArcAbility ability in motion.Abilities)
            {
                if (ability is IArcAttack attack && attack.StateOf(capabilityId, health) is { } state)
                {
                    return state;
                }
            }

            return ArcAttackState.Unusable;
        }
    }
}
