namespace Ares.Raid.World.Players;

/// <content>The winds of the Frigate that stop for the character once its client knows of it.</content>
public sealed partial class PlayerChannels
{
    /// <summary>The winds of the Frigate the character's simulation leaves out on its next frame, a bit for each by its index.</summary>
    public uint StoppedShipWinds => _frames.Movement is { } movement ? movement.StoppedWindsAt(movement.Frame + 1) : 0;

    /// <inheritdoc />
    bool IPlayerChannelsContext.StopShipWinds(uint stopped)
    {
        if (_frames.Movement is not { } movement)
        {
            return false;
        }

        movement.StopWinds(movement.Frame + 1, stopped);
        return true;
    }
}
