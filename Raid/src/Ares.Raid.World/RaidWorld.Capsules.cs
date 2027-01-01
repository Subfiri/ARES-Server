using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The landing of the MultiProbe extraction capsules.</content>
public sealed partial class RaidWorld
{
    // How hard a capsule that touches down pushes at a distance: in even steps (guess 17, docs/content-files/extraction-capsules.md).
    private static readonly BlastPush s_landingPush =
        BlastPush.Even(MultiProbeDefaults.LandingPushRadius, MultiProbeDefaults.HardestLandingPush, MultiProbeDefaults.WeakestLandingPush);

    // Moves the MultiProbe consoles and capsules on. One that touches down pushes away whoever is near, hardest right below
    // it, and clears away what raiders put down there.
    private void AdvanceMultiProbes(double world)
    {
        MultiProbeStates.Advance(world);
        while (MultiProbeStates.TryTakeTouchdown(out MultiProbeCapsule? capsule))
        {
            Vector3D spot = capsule.Spot.Location;
            foreach (RaidPlayer player in Players)
            {
                if (player is not { Sheltered: false, Motion.Motion.Position: var feet } || !Touches(player, Double3.From(spot), MultiProbeDefaults.LandingPushRadius))
                {
                    continue;
                }

                double distance = Math.Min((Double3.From(feet) - Double3.From(spot)).Length(), MultiProbeDefaults.LandingPushRadius);
                player.Shove(new Push(s_landingPush.At(distance), AwayFrom(spot, feet)));
            }

            Mines.Clear(place => Cleared(place, spot), world);
            Barricades.Clear(place => Cleared(place, spot), world);
            PlacedZiplines.Clear(place => Cleared(place, spot));
            Traps.Clear(place => Cleared(place, spot));
        }
    }

    // Whether something that stands at a place is cleared away by the capsule that touches down at a spot. That this takes all
    // that raiders put up is guess 18 (docs/content-files/extraction-capsules.md).
    private static bool Cleared(Vector3D place, Vector3D spot) => (Double3.From(place) - Double3.From(spot)).Length() <= MultiProbeDefaults.LandingClearRadius;
}
