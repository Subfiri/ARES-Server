namespace Ares.Raid.World.Players;

/// <summary>Why an operator command could not act.</summary>
public enum AdminRefusal
{
    /// <summary>The command acted.</summary>
    None,

    /// <summary>The character is not possessed yet.</summary>
    NotPossessed,

    /// <summary>The player has extracted (an elevator left with them, or an operator extracted them).</summary>
    Departed,

    /// <summary>An earlier teleport has not reached the client yet.</summary>
    TeleportPending,

    /// <summary>The character is in a server-run interaction (a breach, search, open container or elevator hold).</summary>
    Busy,

    /// <summary>The destination is outside the range a frame can carry.</summary>
    OutOfRange,

    /// <summary>No container has that index.</summary>
    NoSuchContainer,

    /// <summary>The raid has no ids left for another container.</summary>
    NoContainerIds,

    /// <summary>The raid spawned as many ARCs as it can.</summary>
    NoArcIds,

    /// <summary>The game data is older than the ARC and does not hold it.</summary>
    NoArcData,

    /// <summary>The map has no ARC spawner with that id.</summary>
    NoSuchSpawner,

    /// <summary>The spawner's enemy table does not hold the ARC.</summary>
    SpawnerLacksArc,

    /// <summary>The raid has no ARC with that number, or it was despawned.</summary>
    NoSuchArc,

    /// <summary>The ARC is dead or takes no damage, has no such part, or the part is broken already.</summary>
    ArcUndamaged,

    /// <summary>The ARC is a wreck.</summary>
    ArcWrecked,

    /// <summary>The ARC is on a lift already.</summary>
    ArcLifted,

    /// <summary>The ARC cannot fire: it is dead or a wreck, has no weapon, or is firing already.</summary>
    ArcCannotFire,

    /// <summary>No item has that technical name.</summary>
    NoSuchItem,

    /// <summary>The item cannot be carried in a raid (a currency, cosmetic or item with child slots).</summary>
    ItemNotCarried,

    /// <summary>The quantity is not between 1 and the item's stack size.</summary>
    InvalidQuantity,

    /// <summary>Every pickup channel of the player's client is in use right now.</summary>
    NoPickupChannels,

    /// <summary>The character is not up: it is downed or dead already.</summary>
    NotAlive,

    /// <summary>The character is dead already.</summary>
    Dead,

    /// <summary>The character is not downed.</summary>
    NotDowned,

    /// <summary>The character is downed.</summary>
    Downed,
}
