using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>How comfortable a giant is at the height it is above the ground.</summary>
/// <param name="Height">The height, in centimetres.</param>
/// <param name="Least">The least it is comfortable at.</param>
/// <param name="Most">The most it is comfortable at.</param>
/// <param name="High">Whether its legs do not reach the ground any more.</param>
/// <param name="Low">Whether it is in the lower half of those heights, or below.</param>
/// <param name="Comfort">How comfortable it is, from 0 to 1.</param>
/// <param name="Clear">How far it is from being right above the ground, from 0 to 1.</param>
internal readonly record struct ArcGaitHeight(double Height, double Least, double Most, bool High, bool Low, double Comfort, double Clear)
{
    /// <summary>Works it out.</summary>
    /// <param name="height">The height, in centimetres.</param>
    /// <param name="heights">The heights of the ARC, changed by how it stands.</param>
    /// <param name="reaches">What its legs multiply them with.</param>
    /// <param name="ground">The shares of the comfortable heights where it gets uncomfortable.</param>
    /// <returns>It.</returns>
    public static ArcGaitHeight Of(double height, ArcGaitHeights heights, ArcGaitReaches reaches, ArcGaitGround ground)
    {
        double least = heights.Least * reaches.Least;
        double most = heights.Most * reaches.Most;
        double panic = heights.Panic < 0 || reaches.Panic < 0 ? least : heights.Panic * reaches.Panic;
        double range = most - least;
        (double top, double bottom) = (range * ground.SoftTop, range * ground.SoftBottom);
        (bool low, double comfort) = height > most ? (false, 0)
            : height < least ? (true, 0)
            : height > least + bottom && height < most - top ? (false, 1)
            : height < least + (range / 2) ? (true, (height - least) / bottom)
            : (false, (most - height) / top);
        double soft = (most - panic) * ground.SoftBottom;
        double clear = soft > 0 ? Math.Clamp((height - panic) / soft, 0, 1) : height >= panic ? 1 : 0;
        return new ArcGaitHeight(height, least, most, height > heights.Reach * reaches.Reach, low, comfort, clear);
    }

    /// <summary>A value that is another one right above the ground.</summary>
    /// <param name="low">The value there.</param>
    /// <param name="otherwise">The value anywhere else.</param>
    /// <returns>The value here.</returns>
    public double Near(double low, double otherwise) => Clear < 1 ? ArcHoverMath.Lerp(low, otherwise, Clear) : otherwise;
}
