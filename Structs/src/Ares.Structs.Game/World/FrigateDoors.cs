namespace Ares.Structs.Game.World;

/// <summary>A door aboard the Frigate that opens by itself, for who comes near it (<c>AMotionSensorDoorFrigate</c>) or with power. Its places are from the ship.</summary>
/// <param name="Door">The door. Its buttons, which other doors have, do nothing.</param>
/// <param name="Sensors">The boxes on the sides of it where the door reacts to raiders; none for one that opens with power.</param>
/// <param name="WeakPoints">Names of the actors raiders have to destroy before it does; none for most.</param>
/// <param name="StaysOpen">Whether it stays open once it opened, instead of closing when nobody is near it any more.</param>
public sealed record FrigateDoor(DoorPlacement Door, IReadOnlyList<TriggerBox> Sensors, IReadOnlyList<string> WeakPoints, bool StaysOpen)
{
    /// <summary>Whether it opens once it gets power (<see cref="FrigateDevices"/>) and not for raiders, as the gate to the cargo hold does.</summary>
    public bool OpensWithPower { get; init; }
}

/// <summary>The script class of those doors and the members the tables read.</summary>
public static class FrigateDoorMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ActorClass = "/Script/Angelscript.MotionSensorDoorFrigate";

    /// <summary>The boxes on the two sides of a door, each with the member that says whether the door reacts there (<c>false</c> when nothing sets it).</summary>
    public static IReadOnlyList<(string Box, string Allowed)> Sides { get; } = [("Trigger_A", "bAllowTriggerFromSideA"), ("Trigger_B", "bAllowTriggerFromSideB")];

    /// <summary>Whether the door waits for <see cref="WeakPoints"/>; <c>false</c> when nothing sets it.</summary>
    public const string NeedsWeakPoints = "bRequireWeakPointsDestroyed";

    /// <summary>What has to be destroyed first.</summary>
    public const string WeakPoints = "RequiredWeakPoints";

    /// <summary>Name of a door's component that counts who is near it.</summary>
    public const string Signal = "SignalComponent";

    /// <summary>Script path of what that component has for each side.</summary>
    public const string SensorClass = "/Script/Angelscript.SignalTrigger_VolumeOverlapFrigate";

    /// <summary>Whether who leaves the box counts no more; the door stays open otherwise. <c>true</c> when nothing sets it.</summary>
    public const string CountsLeaving = "bDecrementOnEndOverlap";
}
