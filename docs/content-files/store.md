# Store

[All content files](README.md)

`store.json` holds what the store sells and where that stands, `store-texts.json` the titles of its sections.

A player pays and gets everything in one step. What is owned once, such as an outfit, an emote or a stencil, can't be bought twice; what
goes to the stash can. A bundle costs less by the price of the products in it that the player owns already. Buying the Premium Pass gives the
premium rewards of every level reached so far, and from then on those of each new level.

Players get Raider Tokens from quests and [Reward Passes](reward-passes.md). ARES has no payments: what the official store sells for real
money, the packs of Raider Tokens and the sets that come with some, costs coins here. `packsForCoins` takes those products away. An operator
can give tokens in the console:

```text
inventory <account> add DA_Item_Currency_Hard 1000
```

## Fields

| Field | Meaning |
| --- | --- |
| `enabled` | `false` closes the store. Players keep what they bought. |
| `packsForCoins` | `false` takes away every product with a `currency` of its own: the packs of Raider Tokens and the sets sold with them. |
| `currency` | The currency everything else costs, by its technical name. |
| `products` | What it sells. |
| `views` | Its pages. |

### Products

| Field | Meaning |
| --- | --- |
| `productId` | The product's id. |
| `name` | Its English name, only for the messages of ARES. The game shows the name of what it gives. |
| `cost` | Its price. |
| `rewards` | What it gives: `item`, a number from the [item ids](README.md#item-ids), `amount` when it is more than 1, and `parts` for what sits in it, such as the parts of an outfit. For a bundle, what it gives besides its products. |
| `bundle` | Optional. The products a bundle is made of. |
| `currency` | Optional. What the product costs instead of the store's currency, by its technical name. The products of a bundle cost the same currency as the bundle. |
| `assetId` | Optional. The game's name and picture of a bundle. The game finds them by it, so a new number has none. |

### Pages

The game knows its pages by `viewId` and the look of a section by `typeId`, so keep both. A section with a title is a row of tiles.

| Field | Meaning |
| --- | --- |
| `views[].name` | The page's English name, only for you. |
| `sections[].sectionId` | The section's id. Its title in `store-texts.json` stands under it. |
| `entries[].entryId` | The entry's id. |
| `entries[].productId` | The product it shows. A product without an entry isn't sold. |
| `entries[].place` | Where it stands in the section; the lowest comes first. |
| `entries[].startAt`, `endAt` | Optional. When it is sold there, in Unix seconds. |

This `my-changes/store.json` sells the Volare outfit for 500 Raider Tokens:

```json
{ "products": [ { "productId": 100370605, "cost": 500 } ] }
```

And this sells no packs for coins:

```json
{ "packsForCoins": false }
```

## Titles

`store-texts.json` holds the titles by language, then by section:

```json
{ "en": { "279359571": "FEATURED" }, "pt-BR": { "279359571": "DESTAQUES" } }
```

The file has the official titles in English and Brazilian Portuguese. Other languages show English until somebody adds theirs.

## Not like the official game

- The packs of Raider Tokens and the sets that come with some cost coins instead of real money: 10,000 for each dollar of the official
  price, which is a choice of ARES.
- Raids play only the eight emotes every raider has. Emotes from the store are owned, but can't be played yet.
- How the official server answers a purchase isn't known. ARES answers with what changed, like the other calls of the store.
