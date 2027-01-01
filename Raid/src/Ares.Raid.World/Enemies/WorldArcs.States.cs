using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The ARCs' blackboard states. Every client is sent the same state of an ARC, each coded against what that client has, so a
/// state is built once and kept until the ARCs advance or something else changes one: a hit, a noise, an order.
/// </summary>
public sealed partial class WorldArcs
{
    // The states built since anything changed, by the ARC's index.
    private readonly Dictionary<int, BuiltState> _states = [];

    /// <summary>
    /// An ARC's blackboard state now (see <see cref="ArcFrames.State"/>): its pose, AI state, combat record, damage table,
    /// debris list and turret aim (<see cref="TurretAim"/>).
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The slots by index.</returns>
    public IReadOnlyDictionary<int, PendulumSlot> State(WorldArc arc)
    {
        // A wreck is emptied by the player who loots it, not here.
        int full = WreckLoot?.Full(arc.Index) ?? 0;
        if (_states.TryGetValue(arc.Index, out BuiltState built) && built.Full == full)
        {
            return built.Slots;
        }

        IReadOnlyDictionary<int, PendulumSlot> slots = StateWith(arc, partsRemoved: true);
        _states[arc.Index] = new BuiltState(slots, full);
        return slots;
    }

    // Something changed an ARC: the states are built anew. All of them, as one ARC's alarm or explosion reaches others.
    private void ForgetStates() => _states.Clear();

    private IReadOnlyDictionary<int, PendulumSlot> StateWith(WorldArc arc, bool partsRemoved)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        ArcHealth? health = motion.Health;
        return ArcFrames.State(arc.Class.Blackboard, ShownPose(arc), AiState(arc), motion.CombatRecord, health?.Table, health?.Debris, TurretAim(arc), OwnSlots(arc, partsRemoved));
    }

    // A state and how many parts of the ARC's wreck held something then.
    private readonly record struct BuiltState(IReadOnlyDictionary<int, PendulumSlot> Slots, int Full);
}
