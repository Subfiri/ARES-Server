using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The component of an ARC that holds on to players (<c>UGrabAttachmentPositionalComponent</c>). While the ARC is attached to
/// a character, the client keeps it at the place of that character's body this component names, whatever the body does.
/// </summary>
public static class ArcGrabAttachment
{
    /// <summary>Class whose calls the component has.</summary>
    public const string ComponentClass = ClassPaths.GrabAttachmentPositionalComponent;

    /// <summary>Name of the component inside its ARC.</summary>
    public const string ComponentName = "GrabAttachmentPositionalComponent";

    /// <summary>Export checksum of the component. Its own is not known; 0 makes the client skip the check.</summary>
    public const uint ExportChecksum = 0;

    /// <summary>The call that tells clients whom the ARC holds on to, and where.</summary>
    public const string Attached = FunctionNames.MulticastActivateAttachmentFixup;

    /// <summary>The parameters of <see cref="Attached"/>.</summary>
    /// <param name="since">World time the client is told, in seconds.</param>
    /// <param name="character">The character it holds on to.</param>
    /// <param name="place">Which of the character's places: 0 for the front, 1 for the left, 2 for the right.</param>
    /// <returns>The parameters by name.</returns>
    public static IReadOnlyDictionary<string, object?> AttachedTo(double since, ulong character, int place) => new Dictionary<string, object?>
    {
        [PropertyNames.InStartTimestamp] = since,
        [PropertyNames.AttachedToCharacterIn] = character,
        [PropertyNames.AttachPointIndex] = place,
    };
}
