using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>A dome an ARC shields itself with (<see cref="ArcDome"/>), which stops what is fired into it from outside.</summary>
internal interface IArcShield : IArcAbility
{
    /// <summary>The dome as clients see it.</summary>
    ArcShieldView View { get; }

    /// <summary>Radius of its sphere, in centimetres.</summary>
    double Radius { get; }

    /// <summary>How far above the ARC's frame its middle is, in centimetres.</summary>
    double Height { get; }

    /// <summary>For how long it is up from when it went up, in seconds.</summary>
    double Seconds { get; }

    /// <summary>When hits last broke it, on the raid clock in seconds; negative infinity for never.</summary>
    double BrokeAt { get; }

    /// <summary>Whether the ARC fires no laser while it is up.</summary>
    bool Silences { get; }

    /// <summary>Whether the thrown things it stops are gone there without going off; otherwise they fly through it.</summary>
    bool StopsThrown { get; }

    /// <summary>It stopped something.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    void Struck(double now);
}

/// <summary>The dome of an ARC as its clients see it.</summary>
/// <param name="Up">Whether it is up.</param>
/// <param name="Hits">How many hits it has left, which is only shown.</param>
/// <param name="Broke">Whether hits broke it when it last went down; null for a dome that nothing breaks.</param>
public readonly record struct ArcShieldView(bool Up, double Hits, bool? Broke = null);
