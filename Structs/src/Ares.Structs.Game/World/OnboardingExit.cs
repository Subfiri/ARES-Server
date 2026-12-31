using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>How the game mode of the onboarding raid sends a player back to the main menu.</summary>
public static class OnboardingExit
{
    private const string Texts = "/Game/Pioneer/UI/Localization/ST_GameMode.ST_GameMode";

    /// <summary>
    /// The client's option that says it finished the raid; its menu asks for the raid while neither this nor the account's step is set. The
    /// game's tag files lack this tag. The name is the one its scripts spell, <c>GameplayOption_FTUE_ClientOnboardingLevelCompletedV2</c>,
    /// with the points of its neighbours, so it is not proven that the client takes it.
    /// </summary>
    public const string CompletedOption = "GameplayOption.FTUE.ClientOnboardingLevelCompletedV2";

    /// <summary>Seconds from the end of the raid until the client is sent back.</summary>
    public const double Seconds = 0.5;

    /// <summary>The reason shown after extracting.</summary>
    public static StringTableText Done { get; } = new(Texts, "ID_GAMEMODE_EXITREASON_PRACTICE_DONE");

    /// <summary>The reason shown after giving up, and after dying.</summary>
    public static StringTableText Lost { get; } = new(Texts, "ID_GAMEMODE_EXITREASON_SURRENDER");
}
