using Ares.Raid.World.Actors;

namespace Ares.Raid.World.Movement;

/// <content>
/// The wind on the character, which blows for it as its own client has it: the Frigate's (<see cref="ShipWind"/>), whose parts
/// stop one by one, and shelter from it and from a storm's (<see cref="StormWind"/>).
/// </content>
public sealed partial class PlayerMovement
{
    private FrameChanges<uint> _stoppedWinds = new(0);
    private FrameChanges<bool> _sheltered = new(false);

    /// <summary>The raid's Frigate, whose wind pushes the character once it has come down, or null for none.</summary>
    public RoundFrigate? Frigate { get; init; }

    /// <summary>
    /// Winds of the Frigate stop for the character from a frame on: its client has learned of it. Ticks from that frame that
    /// have run already run again on the next revision.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    /// <param name="stopped">All winds that blow no more, a bit for each by its index.</param>
    public void StopWinds(uint frame, uint stopped)
    {
        _stoppedWinds.Set(frame, stopped);
        RunAgainFrom(frame);
    }

    /// <summary>The winds of the Frigate that blow no more for the character on a frame.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>A bit for each by its index.</returns>
    public uint StoppedWindsAt(uint frame) => _stoppedWinds.At(frame);

    /// <summary>Whether no wind, neither a storm's nor the Frigate's, moves the character on its next tick.</summary>
    public bool Sheltered => _sheltered.At(Frame + 1);

    /// <summary>
    /// The wind stops moving the character, or does so again, from its next tick on: its client has learned of it.
    /// </summary>
    /// <param name="sheltered">Whether no wind moves it.</param>
    public void Shelter(bool sheltered) => _sheltered.Set(Frame + 1, sheltered);
}
