using Ares.Common.Game.Plugins;
using Ares.Raid.World;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Plugins;
using HarmonyLib;

namespace SofterFalls;

/// <summary>The settings in <c>settings.json</c>.</summary>
/// <param name="Percent">How much of the damage of a fall is left, from 0 to 100.</param>
public sealed record Settings(int Percent);

/// <summary>Falls hurt less. ARES has no hook for falls, so this changes its method with Harmony.</summary>
public sealed class SofterFallsPlugin : RaidPlugin
{
    private const int FullHealth = 100;

    // A fall of twenty metres, in the game's centimetres.
    private const double Example = 2000;

    /// <inheritdoc />
    public override void OnStarted(RaidGameData gameData)
    {
        int percent = Plugin.Settings<Settings>().Percent;
        if (percent is < 0 or > 100)
        {
            throw new PluginException("percent must be from 0 to 100");
        }

        // The patch works since before this line, still without changing anything. Calling the method shows that it does.
        double before = FallDamage.Damage(Example, FullHealth, 1);
        FallDamagePatch.Share = percent / 100d;
        Plugin.Log(FormattableString.Invariant($"a fall of 20 m takes {FallDamage.Damage(Example, FullHealth, 1):0.#} health instead of {before:0.#}"));
    }
}

/// <summary>
/// What Harmony adds to <see cref="FallDamage.Damage"/>. ARES applies every class with <c>[HarmonyPatch]</c> before the raid starts, and
/// doesn't start when the method is gone.
/// </summary>
[HarmonyPatch(typeof(FallDamage), nameof(FallDamage.Damage))]
internal static class FallDamagePatch
{
    /// <summary>The part of the damage that is left. Static, as patches are: each raid is a process of its own.</summary>
    public static double Share { get; set; } = 1;

    // Runs after ARES's method: gets what it returned, and returns what its caller gets.
    [HarmonyPostfix]
    private static double Soften(double damage) => damage * Share;
}
