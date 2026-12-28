using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Plugins;
using Ares.Structs.Backend.Progression;
using Microsoft.Extensions.DependencyInjection;

namespace ExtendedFreeLoadout;

/// <summary>Gives every free loadout a random weapon with its ammo, and random healing items and gadgets.</summary>
public sealed class FreeLoadoutPlugin : HostPlugin
{
    private Settings _settings = null!;

    /// <summary>A console command, so the operator can look at a loadout without starting a raid.</summary>
    public override IReadOnlyList<ConsoleCommand> Commands =>
    [
        new("free-loadout", ["free-loadout  Show an example of the free loadouts players get"], (_, _, reply) =>
        {
            PlayerItemContainer empty = new([]);
            PlayerLoadoutState example = ChangeFreeLoadout(new PlayerLoadoutState(null, null, null, null, empty, empty, empty), DateTimeOffset.UtcNow);
            foreach (OwnedItem item in example.Backpack.Items.Concat(example.QuickUse.Items).Prepend(example.MainWeapon!))
            {
                reply($"{item.Quantity} x {item.Type}");
            }
        }, MaximumWords: 1),
    ];

    /// <summary>Reads the settings and checks them, so that a mistake stops Host with a clear message and not a player in the menu.</summary>
    public override void OnStarted(IServiceProvider services)
    {
        _settings = Plugin.Settings<Settings>();
        if (_settings.MinAmmoStacks < 1 || _settings.MaxAmmoStacks < _settings.MinAmmoStacks)
        {
            throw new PluginException("minAmmoStacks must be at least 1, and maxAmmoStacks not less than it");
        }

        // Every item must be one this version of the game has, and must fit into one slot.
        LoadoutDefinitions items = services.GetRequiredService<LoadoutDefinitions>();
        CheckWeights("weapons", _settings.Weapons.Select(weapon => weapon.Weight));
        foreach (Weapon weapon in _settings.Weapons)
        {
            Check(weapon.Name, 1);
            Check(weapon.Ammo, weapon.AmmoPerStack);
        }

        foreach (QuickUseStack stack in _settings.QuickUse)
        {
            CheckWeights("the items of quickUse", stack.Items.Select(item => item.Weight));
            if (stack.MinQuantity < 1 || stack.MaxQuantity < stack.MinQuantity)
            {
                throw new PluginException("minQuantity in quickUse must be at least 1, and maxQuantity not less than it");
            }

            foreach (Item item in stack.Items)
            {
                Check(item.Name, stack.MaxQuantity);
            }
        }

        return;

        void Check(string name, int quantity)
        {
            if (!items.AssetIds.TryGetValue(name, out long id) || !items.ByAsset.TryGetValue(id, out ItemDescription? item))
            {
                throw new PluginException($"the settings name {name}, which is no item of this version of the game");
            }

            long most = item.Stackable ? item.MaxAmount : 1;
            if (quantity < 1 || quantity > most)
            {
                throw new PluginException($"the settings have {quantity} of {name}, and a slot holds 1 to {most}");
            }
        }

        static void CheckWeights(string list, IEnumerable<int> weights)
        {
            int[] all = [.. weights];
            if (all.Length == 0 || all.Any(weight => weight < 1))
            {
                throw new PluginException($"{list} needs at least one entry, and each a weight of at least 1");
            }
        }
    }

    /// <summary>Replaces the weapon, the backpack and the quick-use slots. The augment and the shield stay as ARES picked them.</summary>
    public override PlayerLoadoutState ChangeFreeLoadout(PlayerLoadoutState loadout, DateTimeOffset now)
    {
        Weapon weapon = Pick(_settings.Weapons, weapon => weapon.Weight);
        int stacks = Random.Shared.Next(_settings.MinAmmoStacks, _settings.MaxAmmoStacks + 1);
        List<OwnedItem> quickUse = [];
        foreach (QuickUseStack stack in _settings.QuickUse)
        {
            if (Random.Shared.Next(100) < stack.ChancePercent)
            {
                quickUse.Add(NewItem(Pick(stack.Items, item => item.Weight).Name, Random.Shared.Next(stack.MinQuantity, stack.MaxQuantity + 1), quickUse.Count));
            }
        }

        return loadout with
        {
            MainWeapon = NewItem(weapon.Name, 1, null),
            Backpack = new PlayerItemContainer([.. Enumerable.Range(0, stacks).Select(slot => NewItem(weapon.Ammo, weapon.AmmoPerStack, slot))]),
            QuickUse = new PlayerItemContainer(quickUse),
        };

        // Every item needs an id of its own. An item in a backpack or a quick-use slot also needs its place there.
        OwnedItem NewItem(string type, int quantity, int? slot) =>
            new(Guid.NewGuid().ToString("D"), type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, Plugin.Id, now.ToUnixTimeMilliseconds()) { Slot = slot };
    }

    private static T Pick<T>(IReadOnlyList<T> choices, Func<T, int> weight)
    {
        int roll = Random.Shared.Next(choices.Sum(weight));
        return choices.First(choice => (roll -= weight(choice)) < 0);
    }
}
