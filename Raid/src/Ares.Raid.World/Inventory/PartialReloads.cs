using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// A firearm's partial reload timeline (<c>UWeaponItem.CalcReloadStep</c> and <c>CalcReloadDurationFromPartialStep</c>):
/// an interrupted reload keeps the last step it passed, and the next reload resumes from that step.
/// </summary>
/// <remarks>
/// The steps sit on the authored partial reload timeline. A full reload longer than that timeline spreads the extra time
/// over the resizing steps by weight; a shorter one compresses the timeline to fit.
/// </remarks>
public static class PartialReloads
{
    /// <summary>The step an interrupted reload keeps, or <c>-1</c> for none (the next reload is a full one).</summary>
    /// <param name="firearm">The firearm's authored values.</param>
    /// <param name="fullSeconds">The full reload time with its modifiers.</param>
    /// <param name="leftSeconds">Reload time left when the reload was interrupted.</param>
    /// <returns>The index of the last step whose point the reload passed, or <c>-1</c>.</returns>
    public static int Step(FirearmDefinition firearm, double fullSeconds, double leftSeconds)
    {
        ArgumentNullException.ThrowIfNull(firearm);
        if (Timeline(firearm, fullSeconds) is not { } timeline)
        {
            return -1;
        }

        double elapsed = fullSeconds - Math.Min(leftSeconds, fullSeconds);
        IReadOnlyList<PartialReloadStep> steps = firearm.PartialReloadSteps;
        double added = 0;
        for (int index = 0; index < steps.Count; index++)
        {
            added += steps[index].Resizes ? timeline.Extra * steps[index].ResizeWeight / timeline.Weights : 0;
            if (elapsed < (steps[index].PartialSeconds * timeline.Scale) + added)
            {
                return index - 1;
            }
        }

        return steps.Count - 1;
    }

    /// <summary>The time a reload resumed from <paramref name="step"/> takes.</summary>
    /// <param name="firearm">The firearm's authored values.</param>
    /// <param name="fullSeconds">The full reload time with its modifiers.</param>
    /// <param name="step">The step the reload resumes from.</param>
    /// <returns>The reload time, or <paramref name="fullSeconds"/> when the firearm has no such step.</returns>
    public static double ResumeSeconds(FirearmDefinition firearm, double fullSeconds, int step)
    {
        ArgumentNullException.ThrowIfNull(firearm);
        if (Timeline(firearm, fullSeconds) is not { } timeline || step < 0 || step >= firearm.PartialReloadSteps.Count)
        {
            return fullSeconds;
        }

        IReadOnlyList<PartialReloadStep> steps = firearm.PartialReloadSteps;
        double added = steps.Take(step + 1).Where(entry => entry.Resizes).Sum(entry => timeline.Extra * entry.ResizeWeight / timeline.Weights);
        return fullSeconds - ((steps[step].PartialSeconds * timeline.Scale) + added) + steps[step].EntrySeconds;
    }

    /// <summary>The timeline's scale, the extra time the resizing steps share, and their total weight; null without one.</summary>
    private static (double Scale, double Extra, double Weights)? Timeline(FirearmDefinition firearm, double fullSeconds)
    {
        if (!firearm.PartialReload || firearm.PartialReloadAnimationScale <= 0 || firearm.PartialReloadSeconds <= 0)
        {
            return null;
        }

        double scale = 1 / firearm.PartialReloadAnimationScale;
        double extra = fullSeconds - (firearm.PartialReloadSeconds * scale);
        if (extra < 0)
        {
            scale = fullSeconds / firearm.PartialReloadSeconds;
            extra = 0;
        }

        double weights = firearm.PartialReloadSteps.Where(entry => entry.Resizes).Sum(entry => entry.ResizeWeight);
        return weights > 0 ? (scale, extra, weights) : null;
    }
}
