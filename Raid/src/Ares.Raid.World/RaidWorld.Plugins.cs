using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World;

public sealed partial class RaidWorld
{
    // Seconds the result of a player who left waits for the plugins, which are asked with the next server tick.
    private const double SecondsForPluginResults = 5;

    // The code of the plugins, which the raid calls at its hooks.
    private RaidPlugins Plugins { get; }

    // Whether an ARC may sense, target, or be provoked by a player component.
    private bool CanArcTarget(WorldArc arc, ulong target) =>
        PlayerOf(target) is not { } player || Plugins.CanArcTarget(this, arc, player) != false;

    // Whether an ARC may sense and target another ARC.
    private bool CanArcTargetArc(WorldArc attacker, WorldArc target) =>
        Plugins.CanArcTargetArc(this, attacker, target) == true;

    // Whether an ARC in combat should flee from a player component.
    private bool ShouldArcFlee(WorldArc arc, ulong target) =>
        PlayerOf(target) is { } threat && Plugins.ShouldArcFlee(this, arc, threat) == true;

    // Incoming damage multiplier for a player hit, ignoring negative or non-finite answers.
    private double DamageScale(long? attacker, RaidPlayer victim) =>
        Plugins.DamageMultiplier(this, attacker is { } id ? Player(id) : null, victim) is { } scale && double.IsFinite(scale) && scale >= 0 ? scale : 1;

    // Multiplier of an attack on an ARC, ignoring negative or non-finite answers.
    private double ArcDamageScale(WorldArc arc, uint instigator) =>
        Plugins.ArcDamageMultiplier(this, arc, OwnerOf(instigator) is { } id ? Player(id) : null) is { } scale && double.IsFinite(scale) && scale >= 0 ? scale : 1;

    // Asks the plugins what they add to the results of the players who left, once nothing more happens to their characters.
    private void CompleteResults()
    {
        if (!Plugins.GiveResults)
        {
            return;
        }

        foreach (RaidPlayer player in Players)
        {
            if (player is { Left: true, HasPluginResults: false } and not { LeavesBody: true, Vitals.IsDead: false })
            {
                player.AddPluginResults(player.End is null ? null : Plugins.ResultFor(this, player));
            }
        }
    }

    /// <summary>
    /// Places an ARC at a world location and rotation and holds it there, overriding its own movement, until placed again or
    /// destroyed. For plugins: ARES itself never calls it. ARC laser beam color is client-fixed and cannot be changed here.
    /// </summary>
    /// <param name="arc">The ARC to place.</param>
    /// <param name="location">World location, in centimetres.</param>
    /// <param name="rotation">Actor rotation, in degrees.</param>
    /// <returns>Whether the ARC was placed (false for a destroyed ARC, a wreck, an ARC not in this raid, or non-finite values).</returns>
    public bool PlaceArc(WorldArc arc, Vector3D location, Rotator rotation) => Arcs.Place(arc, location, rotation);

    /// <summary>
    /// Whether the result of a player who left can go to Host. It waits until the plugins that add to it were asked, but not for long: a raid
    /// that hangs in a plugin still gives Host what the player carries home.
    /// </summary>
    /// <param name="player">A player who left.</param>
    /// <returns>False while it waits.</returns>
    internal bool HasFinalResult(RaidPlayer player) =>
        !Plugins.GiveResults || player.End is null || player.HasPluginResults || Clock() - player.LeftAt > SecondsForPluginResults;
}
