using Ares.Raid.World.Collision;

namespace Ares.Raid.World.Enemies.Movement;

/// <content>What it knows of each foot.</content>
internal sealed partial class ArcStride
{
    // One foot: what it stands on or lands on next, where it is, where its latest step leads from and to, how much of that it did,
    // how high it goes, and how long it has stood since.
    private readonly record struct Foot(ArcFooting Footing)
    {
        public Double3 At { get; init; } = Footing.Place;

        public bool Swings { get; init; }

        public Double3 From { get; init; } = Footing.Place;

        public Double3 To { get; init; } = Footing.Place;

        public double Through { get; init; }

        public double Stood { get; init; }

        // It stepped while the ARC stood, so it is as near to where it belongs as it gets, such as before a wall.
        public bool Kept { get; init; }

        public double Lift { get; init; }

        // Whether its leg is gone.
        public bool Lost { get; init; }
    }
}
