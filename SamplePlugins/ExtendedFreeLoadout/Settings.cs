namespace ExtendedFreeLoadout;

/// <summary>The settings in <c>settings.json</c>. The names are the same there, in camel case.</summary>
/// <param name="MinAmmoStacks">The fewest stacks of ammo in the backpack.</param>
/// <param name="MaxAmmoStacks">The most.</param>
/// <param name="QuickUse">What goes into the quick-use slots, one stack each.</param>
/// <param name="Weapons">The weapons one is picked from.</param>
public sealed record Settings(int MinAmmoStacks, int MaxAmmoStacks, IReadOnlyList<QuickUseStack> QuickUse, IReadOnlyList<Weapon> Weapons);

/// <summary>A stack in a quick-use slot.</summary>
/// <param name="ChancePercent">How often a loadout has it.</param>
/// <param name="MinQuantity">The smallest stack.</param>
/// <param name="MaxQuantity">The largest.</param>
/// <param name="Items">The items one is picked from.</param>
public sealed record QuickUseStack(int ChancePercent, int MinQuantity, int MaxQuantity, IReadOnlyList<Item> Items);

/// <summary>An item that can be picked.</summary>
/// <param name="Name">Its technical name.</param>
/// <param name="Weight">How likely it is next to the others: 4 is picked twice as often as 2.</param>
public sealed record Item([property: System.Text.Json.Serialization.JsonPropertyName("item")] string Name, int Weight);

/// <summary>A weapon that can be picked, with its ammo.</summary>
/// <param name="Name">Its technical name.</param>
/// <param name="Ammo">The technical name of its ammo.</param>
/// <param name="AmmoPerStack">How much ammo is in a stack.</param>
/// <param name="Weight">How likely it is next to the others.</param>
public sealed record Weapon([property: System.Text.Json.Serialization.JsonPropertyName("item")] string Name, string Ammo, int AmmoPerStack, int Weight);
