namespace Ares.Host.Services.Inventory;

/// <summary>A message in a player's inbox.</summary>
/// <param name="Id">Its id. No other message of the player ever had it.</param>
/// <param name="SentAt">Unix time in seconds.</param>
/// <param name="Title">The title.</param>
/// <param name="Text">The text; empty for none.</param>
/// <param name="Items">What the player can claim from it, once; empty for nothing.</param>
public sealed record PlayerMessage(long Id, long SentAt, string Title, string Text, IReadOnlyList<PlayerMessageItem> Items)
{
    /// <summary>How long a title may be.</summary>
    public const int MaximumTitle = 100;

    /// <summary>How long a text may be.</summary>
    public const int MaximumText = 2000;

    /// <summary>How many items a message may have.</summary>
    public const int MaximumItems = 20;

    /// <summary>How many messages a player can have.</summary>
    public const int MaximumMessages = 100;

    /// <summary>The player has read it.</summary>
    public bool Seen { get; init; }

    /// <summary>The player has its items.</summary>
    public bool Claimed { get; init; }

    internal bool HasUnclaimedItems => Items.Count > 0 && !Claimed;
}

/// <summary>An item of a <see cref="PlayerMessage"/>.</summary>
/// <param name="GameAssetId">Its asset id.</param>
/// <param name="Amount">How many.</param>
public sealed record PlayerMessageItem(long GameAssetId, long Amount);
