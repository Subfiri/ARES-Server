namespace Ares.Structs.Game;

/// <summary>
/// What the game's script classes set up in their own code, which no cooked asset stores: the game state class a game
/// mode creates and the extraction type an extraction point assigns.
/// </summary>
public static class ScriptWiring
{
    /// <summary>Script class of the game mode the raid maps run; a raid map's game mode class is it or derives from it.</summary>
    public const string SalvageGameMode = "APioneerGameModeSalvage";

    /// <summary>Script class of the game state <see cref="SalvageGameMode"/> creates.</summary>
    public const string SalvageGameState = "APioneerGameStateSalvage";

    /// <summary>Script class of the game mode of a new player's first raid.</summary>
    public const string OnboardingGameMode = "APioneerGameModeOnboarding";

    /// <summary>Script class of the game state <see cref="OnboardingGameMode"/> creates.</summary>
    public const string OnboardingGameState = "APioneerGameStateOnboarding";

    /// <summary>Extraction type tag of the elevators and the airshafts (<c>ASalvageExtractionPoint_Elevator</c>, <c>ASalvageExtractionPoint_Fan</c>).</summary>
    public const string ElevatorExtractionType = "GameMode.Salvage.ExtractionPoint.Elevator";

    /// <summary>Extraction type tag of the metro stations (<c>ASalvageExtractionPoint_Metro</c>).</summary>
    public const string MetroExtractionType = "GameMode.Salvage.ExtractionPoint.Metro";

    /// <summary>Extraction type tag of the raider hatches (<c>ASalvageExtractionPoint_Hatch</c>).</summary>
    public const string HatchExtractionType = "GameMode.Salvage.ExtractionPoint.Hatch";

    /// <summary>Extraction type tag of the MultiProbe points (<c>ASalvageExtractionPointMultiProbe</c>).</summary>
    public const string MultiProbeExtractionType = "GameMode.Salvage.ExtractionPoint.MultiProbe";
}
