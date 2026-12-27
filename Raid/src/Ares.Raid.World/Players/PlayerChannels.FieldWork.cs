using Ares.Raid.Transport;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// Crafting, salvaging, repairs and unloading of guns on the character's own client: the client's calls on the components
/// (named by path until the server names them), what they change, and the outcome the client is shown.
/// </summary>
public sealed partial class PlayerChannels
{
    private PlayerFieldWork _fieldWork = new();
    private ReliableKey? _fieldWorkKey;
    private FieldWorkState _fieldWorkSent = FieldWorkState.None;

    /// <summary>Crafting, salvaging, repair and unloading calls that changed nothing.</summary>
    public int RejectedFieldWork => _fieldWork.Rejected;

    // The class of a component of the character that crafts, salvages, repairs or unloads; null for any other one. The
    // salvaging component gets no id: the client never hears of it.
    private static string? FieldWorkClass(string component) => component switch
    {
        FieldWorkProtocol.CraftingComponent => ClassPaths.FieldCraftingComponent,
        FieldWorkProtocol.SalvagingComponent => ClassPaths.FieldSalvagingComponent,
        FieldWorkProtocol.RepairComponent => ClassPaths.FieldRepairComponent,
        InventoryBlackboard.ComponentName => ClassPaths.InventoryComponent,
        _ => null,
    };

    private string? FieldWorkClass(ulong component)
    {
        if (component == _player.FieldCrafting)
        {
            return ClassPaths.FieldCraftingComponent;
        }

        if (component == _player.FieldRepair)
        {
            return ClassPaths.FieldRepairComponent;
        }

        return component == _player.Inventory ? ClassPaths.InventoryComponent : null;
    }

    // Calls that name a slot, a recipe or the craft button are taken; the others, and what cannot be read, are counted.
    private void ReceiveFieldWorkCalls(string componentClass, ActorContentBlock content)
    {
        foreach ((NetField field, ActorFieldPayload payload) in _raid.State.Replication.Calls().ReadFields(componentClass, content, RpcDirection.Server))
        {
            try
            {
                switch (field.Name)
                {
                    case FunctionNames.ServerStartOrStopCrafting:
                        _fieldWork.StartOrStop(FieldWorkProtocol.ReadStart(payload));
                        break;
                    case FunctionNames.ServerCraftOffer:
                        _fieldWork.Craft(FieldWorkProtocol.ReadOffer(payload));
                        break;
                    case FunctionNames.ServerSalvageItemInSlot:
                        _fieldWork.Salvage(FieldWorkProtocol.ReadSlot(payload));
                        break;
                    case FunctionNames.ServerRepairItemInSlot:
                        _fieldWork.Repair(FieldWorkProtocol.ReadSlot(payload));
                        break;
                    case FunctionNames.ServerUnloadAmmo:
                        _fieldWork.Unload(FieldWorkProtocol.ReadSlot(payload));
                        break;
                    default:
                        Count($"fieldwork:{field.Name}");
                        break;
                }
            }
            catch (InvalidPacketException)
            {
                Count($"fieldwork:undecodable {field.Name} {payload.PayloadBits}b {Convert.ToHexString(payload.Payload)}");
            }
        }
    }

    // Applies the calls after the inventory moves of the same packet; what finds no room lies at the character's feet.
    private void CommitFieldWork(double now)
    {
        bool able = Phase == DeliveryPhase.Possessed && _member.Vitals.Status == PlayerStateStatus.Alive && !_departure.Departed;
        if (!_fieldWork.Commit(_member, _raid.GameData.FieldWork, _frames, able, now))
        {
            return;
        }

        _families.Of<PlayerPickups>().PlaceDrops(this, now);
        _frames.InventoryChangedAt(InputFrame ?? 0);
    }

    // Names the components to the client once its abilities are granted, then shows it each change of its own crafting and
    // each repair. Its own crafting animation is its own doing: only other clients get the tag.
    private void ServiceFieldWork(ReliableSender sender)
    {
        if (!_abilitiesGranted)
        {
            return;
        }

        if (_fieldWorkKey is not { } naming)
        {
            (ObjectExports exports, ulong[] roots) = _raid.State.FieldWorkExports(_player);
            _fieldWorkKey = sender.Queue(Bunches.Exports(exports, roots));
            // What an earlier connection of the player did is over.
            _fieldWorkSent = _member.FieldWork with { Crafting = false };
            return;
        }

        if (sender.Pending(naming))
        {
            return;
        }

        foreach (RepairReply reply in _fieldWork.TakeReplies())
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.RepairApplied(_player, reply.Slot, reply.Durability).Write));
        }

        FieldWorkState state = _member.FieldWork;
        if (state == _fieldWorkSent)
        {
            return;
        }

        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.FieldWorkChange(_player, _fieldWorkSent, state, null)));
        _fieldWorkSent = state;
    }
}
