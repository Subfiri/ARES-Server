using System.Numerics;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>How a part of an ARC moves during a tick.</summary>
internal struct ArcMotion
{
    /// <summary>How fast the middle of its mass moves, in cm/s.</summary>
    public Vector3 Along;

    /// <summary>How fast it turns, in radians per second about the world's axes.</summary>
    public Vector3 Around;
}

/// <summary>
/// One line along which two parts push each other, or the ground pushes a part: what holds a joint together, turns it or stops
/// it, and what keeps a foot out of the ground and from sliding. A push pushes the second part and pushes the first one back.
/// </summary>
internal struct ArcPush
{
    /// <summary>The line; zero for a push that only turns.</summary>
    public Vector3 Way;

    /// <summary>How much the turning of the first part counts along the line.</summary>
    public Vector3 FirstArm;

    /// <summary>How much the turning of the second part counts along the line.</summary>
    public Vector3 SecondArm;

    /// <summary>How much faster the first part turns back from a push of one.</summary>
    public Vector3 FirstTurn;

    /// <summary>How much faster the second part turns from it.</summary>
    public Vector3 SecondTurn;

    /// <summary>The push that corrects where the parts are.</summary>
    public float Wanted;

    /// <summary>What is left of <see cref="Wanted"/> once they have moved there, so that they keep no speed from it.</summary>
    public float Settled;

    /// <summary>How much it takes to stop a speed of one.</summary>
    public float Brake;

    /// <summary>The share of the push so far that stays; less than all for a spring, which gives way.</summary>
    public float Kept;

    /// <summary>The least it may push.</summary>
    public float Least;

    /// <summary>The most it may push.</summary>
    public float Most;

    /// <summary>How hard it pushes.</summary>
    public float Strength;
}
