namespace Ares.Raid.World.Inventory.Handling;

/// <summary>A value of the spread on its way to a target (<c>FABFloatBlendStruct</c>), each part rounded as it is stored.</summary>
/// <param name="Range">The range it is stored in.</param>
/// <param name="From">What it was when it got its target.</param>
/// <param name="To">Its target.</param>
/// <param name="Current">What it is.</param>
internal readonly record struct SpreadBlend(StoredRange Range, double From = 0, double To = 0, double Current = 0)
{
    /// <summary>It sets off from what it is now to another target (<c>ChangeTarget</c>).</summary>
    public SpreadBlend Toward(double target) => this with { From = Current, To = double.IsFinite(target) ? Range.Round(target) : Current };

    /// <summary>It is <paramref name="share"/> of the way (<c>Lerp</c>).</summary>
    public SpreadBlend At(double share) => double.IsFinite(share) ? Set(From + ((To - From) * share)) : this;

    /// <summary>It is <paramref name="value"/>.</summary>
    public SpreadBlend Set(double value) => double.IsFinite(value) ? this with { Current = Range.Round(value) } : this;
}
