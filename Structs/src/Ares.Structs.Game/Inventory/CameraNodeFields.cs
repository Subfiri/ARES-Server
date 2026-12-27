namespace Ares.Structs.Game.Inventory;

/// <summary>
/// The fields of a camera's item node in the character state (<c>UPendulumCameraItemNode</c>): the numbers of the camera and,
/// among them in the same order, the members of the plain item node.
/// </summary>
public static class CameraNodeFields
{
    /// <summary>Descriptor of the node.</summary>
    public const int Descriptor = 48;

    /// <summary>Pages the node takes in the character state.</summary>
    public const int Pages = 1;

    /// <summary>Field holding how far the arm that holds the camera is turned for a selfie, in degrees (<see cref="Number"/>).</summary>
    public const int SelfieAngleField = 0;

    /// <summary>Field holding the seconds since the aperture last moved a step while its control is held (<see cref="Number"/>).</summary>
    public const int ApertureHoldField = 1;

    /// <summary>Field holding the seconds since the camera was raised (<see cref="Number"/>).</summary>
    public const int CameraUpTimeField = 2;

    /// <summary>Field holding the seconds left until a selfie ends (<see cref="Number"/>).</summary>
    public const int SelfieExitField = 3;

    /// <summary>Field holding the focal length (<see cref="FocalLengthSteps"/> to a millimetre).</summary>
    public const int FocalLengthField = 5;

    /// <summary>Field holding the focus distance (<see cref="FocusDistanceSteps"/> to a centimetre).</summary>
    public const int FocusDistanceField = 6;

    /// <summary>Field naming the node data (<see cref="QuickItemProtocol.ItemNodeDataId"/>).</summary>
    public const int NodeDataField = 7;

    /// <summary>Field holding the amount of the item's stack.</summary>
    public const int ItemCountField = 9;

    /// <summary>Field holding when the latest use ended, biased like the other times; -1 before any.</summary>
    public const int LastUseTimeField = 10;

    /// <summary>Field holding how many photos were taken since the camera was drawn, biased.</summary>
    public const int PhotoCountField = 12;

    /// <summary>Field holding when the control of the flash and the filters went down; -1 while it is not held.</summary>
    public const int FlashPressTimeField = 13;

    /// <summary>Field holding when a gamepad's control of the next lens setting went down; -1 while it is not held.</summary>
    public const int NextLensPressTimeField = 14;

    /// <summary>Field holding how many of the photos were taken with the flash, biased.</summary>
    public const int FlashCountField = 15;

    /// <summary>Field holding the use bits of the plain item node and the camera's own.</summary>
    public const int BitsField = 16;

    /// <summary>Field holding the position of the aperture among the item's.</summary>
    public const int ApertureField = 17;

    /// <summary>Field holding the position of the filter among the item's.</summary>
    public const int FilterField = 18;

    /// <summary>Field holding the usable-item index.</summary>
    public const int AssetField = 19;

    /// <summary>Field holding the durability.</summary>
    public const int DurabilityField = 20;

    /// <summary>Field naming the latest use (<see cref="LastItemUseState"/>).</summary>
    public const int LastUseStateField = 21;

    /// <summary>Field naming why the latest use ended (<see cref="ItemEndUseReason"/>).</summary>
    public const int LastEndUseReasonField = 22;

    /// <summary>Field holding what the controls of the lens change (<see cref="CameraLensControl"/>).</summary>
    public const int LensControlField = 23;

    /// <summary>Field linking the held item object.</summary>
    public const int ItemInstanceField = 24;

    /// <summary>Bit set while the item's secondary use runs (<c>bIsItemSecondaryBeingUsed</c>).</summary>
    public const int SecondaryUseBit = 1;

    /// <summary>Bit set while the camera is turned to the raider who holds it (<c>bIsCameraSelfieMode</c>).</summary>
    public const int SelfieBit = 5;

    /// <summary>Bit set while the camera is up (<c>bIsCameraBeingUsed</c>).</summary>
    public const int CameraUpBit = 6;

    /// <summary>Bit set while the camera goes down once its control is released (<c>bPendingCameraDown</c>).</summary>
    public const int LoweringBit = 7;

    /// <summary>Bit set on a tick the aperture changed (<c>bApertureFStopIndexChangedThisFrame</c>).</summary>
    public const int ApertureChangedBit = 8;

    /// <summary>Bit set while the camera focuses by itself (<c>bAutoFocusDistance</c>), as it does when it is drawn first.</summary>
    public const int AutoFocusBit = 9;

    /// <summary>Bit set while the flash is on (<c>bFlashEnabled</c>).</summary>
    public const int FlashBit = 10;

    /// <summary>Bit set while a turn of the camera waits for it to be all the way up (<c>bPendingSelfieToggle</c>).</summary>
    public const int SelfiePendingBit = 11;

    /// <summary>Steps of the focal length field in a millimetre.</summary>
    public const int FocalLengthSteps = 64;

    /// <summary>Steps of the focus distance field in a centimetre.</summary>
    public const int FocusDistanceSteps = 4;

    /// <summary>What an angle or time field holds for a value, on the grid all such numbers of item nodes share.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The field value.</returns>
    public static ulong Number(double value) => GrapplingHookNodeFields.Number(value);

    /// <summary>The focal length or focus distance the client keeps for one it worked out: the nearest step.</summary>
    /// <param name="value">The value.</param>
    /// <param name="steps">Steps in a unit of it.</param>
    /// <returns>The value, on a step the field can hold.</returns>
    public static double Kept(double value, int steps) => Math.Clamp(Math.Round(value * steps), 0, ushort.MaxValue) / steps;
}

/// <summary>What the controls of a camera's lens change (<c>ECameraLensControlMode</c>), in the order they go through.</summary>
public enum CameraLensControl
{
    /// <summary>The focal length: the zoom.</summary>
    FocalLength = 0,

    /// <summary>The distance in focus.</summary>
    FocusDistance = 1,

    /// <summary>The aperture.</summary>
    Aperture = 2,
}
