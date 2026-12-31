namespace Ares.Structs.Game.World;

/// <summary>
/// Protocol facts of a raid on any map that the installed game's files do not hold: the game mode identifier tag the
/// server sends and matches player starts with, and the global actors it replicates.
/// </summary>
public static class RaidProtocol
{
    /// <summary>Identifier tag of the Salvage game mode; player starts carry it when Salvage may use them.</summary>
    public const string GameModeTag = "GameMode.Salvage";

    /// <summary>Identifier tag of the game mode of a new player's first raid.</summary>
    public const string OnboardingGameModeTag = "GameMode.OnboardingArray";

    /// <summary>Tag of a stage of the raid whose time left the client does not show.</summary>
    public const string HiddenTimerTag = "GameMode.Stage.HideTimer";

    /// <summary>Global actors the server replicates, in channel order.</summary>
    public static IReadOnlyList<GlobalActor> GlobalActors { get; } =
    [
        new("PioneerCharacterMovementGlobalActor", "/Script/Angelscript.PioneerCharacterMovementGlobalActor"),
        new("PioPendulumQueryGlobalActor", "/Script/Angelscript.PioPendulumQueryGlobalActor"),
        new("EmbarkFastReplicatorTransform", "/Script/EmbarkFastReplicator.EmbarkFastReplicatorTransform"),
        new("EmbarkFastReplicatorTransformInterpolator", "/Script/EmbarkGameplay.EmbarkFastReplicatorTransformInterpolator"),
        new("EmbarkActorBlackBoardFastReplicatorTransformInterpolator", "/Script/EmbarkGameplay.EmbarkActorBlackBoardFastReplicatorTransformInterpolator"),
        new("TetherSystem", "/Script/Angelscript.TetherSystem"),
    ];
}
