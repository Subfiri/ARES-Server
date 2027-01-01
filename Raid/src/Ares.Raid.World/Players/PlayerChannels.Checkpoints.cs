using Ares.Common.Maps;
using Ares.Raid.Transport;
using Ares.Raid.World.Onboarding;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>Brings a new player who went down back to their last checkpoint (<see cref="PlayerCheckpoints"/>).</summary>
public sealed partial class PlayerChannels
{
    // How far below a checkpoint's place its ground is looked for, in centimetres.
    private const double CheckpointGroundReach = 200;

    // Whether this client is on its way back to a checkpoint.
    private bool _returning;

    // The client first hears that its character is up. A move that cannot start yet is tried again the next time, and one that a
    // lost connection cut short starts over on the next one.
    private void ServiceCheckpoint(ReliableSender sender)
    {
        if (_member.Checkpoints is not { Returning: true } checkpoints)
        {
            return;
        }

        if (_returning)
        {
            if (TeleportPending)
            {
                return;
            }

            _returning = false;
            checkpoints.Returned();
            return;
        }

        if (LifeShown != PlayerStateStatus.Alive
            || Teleport(Standing(checkpoints.Location), checkpoints.Yaw * Math.PI / 180) != AdminRefusal.None)
        {
            return;
        }

        // The move turns the character, this the player's view.
        ((IPlayerChannelsContext)this).QueueControllerCall(sender, FunctionNames.ClientSetRotation, new Dictionary<string, object?>
        {
            [PropertyNames.NewRotation] = new Rotator(0, checkpoints.Yaw, 0),
            [PropertyNames.ResetCamera] = false,
        });
        _returning = true;
    }

    // The feet of a character whose middle is at a place, on the ground below it when the place is too low for that.
    private Vector3D Standing(Vector3D middle)
    {
        double feet = middle.Z - PlayerStartCapsule.Group.HalfHeight;
        double? ground = _raid.Collision?.GroundHeight(middle.X, middle.Y, middle.Z, CheckpointGroundReach, PlacementFlags.BlocksPawn);
        return middle with { Z = Math.Max(feet, ground ?? feet) };
    }
}
