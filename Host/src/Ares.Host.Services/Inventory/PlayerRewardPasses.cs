namespace Ares.Host.Services.Inventory;

/// <summary>What a player has of the Reward Passes. The points in them are in the wallet.</summary>
/// <param name="Active">The pass the player's points go into.</param>
/// <param name="Claimed">The ids of the entries whose rewards the player got, of every pass.</param>
public sealed record PlayerRewardPasses(long Active, IReadOnlyList<long> Claimed);
