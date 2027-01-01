using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Social;

/// <summary>Request of <c>POST /v1/shared/inbox/get-messages</c>.</summary>
/// <param name="IncludeSeenMessages">Also those the player has read; the menu always asks for them.</param>
public sealed record InboxMessagesRequest([property: JsonPropertyName("includeSeenMessages")] bool IncludeSeenMessages = false);

/// <summary>Response of <c>POST /v1/shared/inbox/get-messages</c>. The menu keeps the order.</summary>
public sealed record InboxMessagesResponse([property: JsonPropertyName("messages")] IReadOnlyList<InboxMessage> Messages);

/// <summary>A message in a player's inbox.</summary>
/// <param name="MessageId">Its id, which the client names it by.</param>
/// <param name="MessageName">Nothing in the client is known to use it.</param>
/// <param name="Payload">What it says.</param>
/// <param name="Seen">The player has read it.</param>
/// <param name="Favorited">The menu doesn't show it.</param>
/// <param name="SentAt">When it was sent, as an ISO 8601 UTC time. The menu leaves out a message without one it can read.</param>
public sealed record InboxMessage(
    [property: JsonPropertyName("messageId")] long MessageId,
    [property: JsonPropertyName("messageName")] string MessageName,
    [property: JsonPropertyName("payload")] InboxMessagePayload Payload,
    [property: JsonPropertyName("seen")] bool Seen,
    [property: JsonPropertyName("favorited")] bool Favorited,
    [property: JsonPropertyName("sentAt")] string SentAt);

/// <summary>
/// What a message says, discriminated by its <c>discriminator</c> member. The client knows some fifty kinds, most of them with words of
/// its own; <see cref="ParameterizedInboxMessage"/> is the one the server writes.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "discriminator")]
[JsonDerivedType(typeof(ParameterizedInboxMessage), ParameterizedInboxMessage.Discriminator)]
public abstract record InboxMessagePayload;

/// <summary>
/// A message with words of the server. The client leaves it out when it has no text for one of the keys, and shows nothing for an empty key.
/// </summary>
/// <param name="TitleStringId">Key of its title among the texts of <see cref="Platform.LocalizationNamespaces.Inbox"/>.</param>
/// <param name="BodyStringId">Key of its text there.</param>
/// <param name="ImageAssetId">Names a picture; empty for none.</param>
/// <param name="ImageLocation">Empty without a picture.</param>
public sealed record ParameterizedInboxMessage(
    [property: JsonPropertyName("titleStringId")] string TitleStringId,
    [property: JsonPropertyName("bodyStringId")] string BodyStringId,
    [property: JsonPropertyName("imageAssetId")] string ImageAssetId = "",
    [property: JsonPropertyName("imageLocation")] string ImageLocation = "") : InboxMessagePayload
{
    public const string Discriminator = "SharedParameterizedMessage";

    /// <summary>What comes with it; null for nothing.</summary>
    [JsonPropertyName("attachment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InboxAttachment? Attachment { get; init; }
}

/// <summary>What comes with a message, discriminated by its <c>discriminator</c> member. The client also knows two kinds of buttons that open a page.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "discriminator")]
[JsonDerivedType(typeof(InboxCompensation), InboxCompensation.Discriminator)]
public abstract record InboxAttachment;

/// <summary>Items the player can claim. The client leaves the message out when it knows no <see cref="Progression.Compensation"/> with the id.</summary>
/// <param name="Id">The id of the <see cref="Progression.Compensation"/>.</param>
public sealed record InboxCompensation([property: JsonPropertyName("id")] string Id) : InboxAttachment
{
    public const string Discriminator = "Compensation";
}

/// <summary>Request of <c>POST /v1/shared/inbox/mark-seen</c> and <c>/delete</c>.</summary>
/// <param name="MessageIds">The messages.</param>
public sealed record InboxMessageIdsRequest([property: JsonPropertyName("messageIds")] IReadOnlyList<long>? MessageIds);
