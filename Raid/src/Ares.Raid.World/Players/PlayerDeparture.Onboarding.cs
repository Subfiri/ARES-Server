using Ares.Raid.Transport;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Players;

/// <summary>
/// The end of a new player's first raid: it has no end of round, so no inventory, experience or journey. The client goes back to the main
/// menu by itself shortly after the player extracted or died, with the reason as its text.
/// </summary>
internal sealed partial class PlayerDeparture
{
    // Server world time the player extracted from the onboarding raid, as this server saw it.
    private double? _onboardingDoneAt;

    // The client remembers that the player finished the raid, so that its menu does not start it again.
    private void FinishOnboarding(IPlayerChannelsContext player, ReliableSender sender, double at)
    {
        player.QueueControllerCall(sender, FunctionNames.ClientSetOptionManagerBoolOption, new Dictionary<string, object?>
        {
            [PropertyNames.OptionTag] = new GameplayTag(OnboardingExit.CompletedOption),
            [PropertyNames.NewValue] = true,
        });
        _onboardingDoneAt = at;
    }

    // The game also takes the character from the player just before the last call; the client leaves the raid with that call anyway.
    private void ServiceOnboarding(IPlayerChannelsContext player, ReliableSender sender, double at)
    {
        if (_endAt is not null || at < (_onboardingDoneAt ?? _defeatAt) + OnboardingExit.Seconds)
        {
            return;
        }

        player.QueueControllerCall(sender, FunctionNames.ClientClearReconnectData, []);
        player.QueueControllerCall(sender, FunctionNames.ClientReturnToMainMenuWithTextReason, new Dictionary<string, object?>
        {
            [PropertyNames.ReturnReason] = _onboardingDoneAt is null ? OnboardingExit.Lost : OnboardingExit.Done,
        });
        _endAt = at;
        LogDefeat(player, _onboardingDoneAt is not null, FunctionNames.ClientReturnToMainMenuWithTextReason, at);
    }
}
