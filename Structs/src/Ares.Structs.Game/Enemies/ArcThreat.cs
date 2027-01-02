namespace Ares.Structs.Game.Enemies;

/// <summary>How dangerous the game rates each ARC. An ARC may weigh its group's threat before it decides to stay with it.</summary>
public static class ArcThreat
{
    private static readonly Dictionary<ArcClass, int> s_levels = new()
    {
        [Arcs.Wasp] = 8,
        [Arcs.Hornet] = 14,
        [Arcs.Pop] = 3,
        [Arcs.Firefly] = 14,
        [Arcs.Rocketeer] = 60,
        [Arcs.Snitch] = 6,
        [Arcs.Turret] = 4,
        [Arcs.Sentinel] = 20,
        [Arcs.Fireball] = 6,
        [Arcs.Tick] = 2,
        [Arcs.Comet] = 13,
        [Arcs.Surveyor] = 8,
        [Arcs.Shredder] = 18,
        [Arcs.Spotter] = 5,
        [Arcs.Skulker] = 8,
        [Arcs.Leaper] = 50,
        [Arcs.Bastion] = 55,
        [Arcs.Bombardier] = 50,
        [Arcs.Queen] = 100,
        [Arcs.Bully] = 50,
        [Arcs.Matriarch] = 100,
        [Arcs.Vaporizer] = 60,
        [Arcs.FrigateCannon] = 25,
        [Arcs.Vaporizer] = 60,
        [Arcs.Turbine] = 30,
        [Arcs.Reclaimer] = 1,
    };

    /// <summary>The threat level of an ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its level; 0 for one the server does not know.</returns>
    public static int Of(ArcClass arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return s_levels.GetValueOrDefault(arc);
    }
}
