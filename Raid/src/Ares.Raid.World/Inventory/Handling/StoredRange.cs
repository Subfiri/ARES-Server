namespace Ares.Raid.World.Inventory.Handling;

/// <summary>A range of values the character state stores in 16 bits (<c>FABFloat</c>).</summary>
/// <param name="Least">The value stored as 0.</param>
/// <param name="Most">The value stored as the highest number.</param>
internal readonly record struct StoredRange(double Least, double Most)
{
    private const double Steps = ushort.MaxValue;

    /// <summary>A value as it is stored; one outside the range is stored as the nearer end.</summary>
    public ulong Store(double value)
    {
        if (!double.IsFinite(Least) || !double.IsFinite(Most) || Most <= Least || !double.IsFinite(value))
        {
            return 0;
        }

        return (ulong)Math.Floor((Math.Clamp((value - Least) / (Most - Least), 0, 1) * Steps) + 0.5);
    }

    /// <summary>A value as it reads back once stored (<c>QuantizeValue</c>).</summary>
    public double Round(double value) =>
        !double.IsFinite(Least) || !double.IsFinite(Most) || Most <= Least
            ? (double.IsFinite(Least) ? Least : 0)
            : Least + (Store(value) / Steps * (Most - Least));
}
