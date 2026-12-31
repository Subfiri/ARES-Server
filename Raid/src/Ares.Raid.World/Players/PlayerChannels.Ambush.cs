using System.Collections.Immutable;
using Ares.Common.Game.Players;
using Ares.Raid.World.Onboarding;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>What the client's film of the ambush does to a new player (<see cref="OnboardingAmbush"/>).</summary>
public sealed partial class PlayerChannels
{
    // What the film told since the last packet: the shares of health the blows take, and that the player is robbed.
    private ImmutableArray<double> _blowsToCommit = [];
    private bool _robberyToCommit;

    // Keeps a call of the film until its packet is through. False for every other call, and for all of them outside the raid with
    // the ambush.
    private bool ReceiveAmbushCall(RpcCodec calls, NetField field, ActorFieldPayload payload)
    {
        if (_raid.Ambush is null)
        {
            return false;
        }

        switch (field.Name)
        {
            case FunctionNames.OnKnockoutServer:
                // It names what blocks the way behind the door, which the server knows itself.
                _robberyToCommit = true;
                return true;
            case FunctionNames.TakeDamage when _blowsToCommit.Length < OnboardingClasses.AmbushBlows.Length:
                try
                {
                    if (calls.ReadParameters(field, payload)[PropertyNames.DamageMultiplier] is not double share)
                    {
                        return false;
                    }

                    _blowsToCommit = _blowsToCommit.Add(share);
                    return true;
                }
                catch (InvalidPacketException)
                {
                    // Counted, not thrown: the call is reliable, so failing the packet makes the client resend it forever.
                    return false;
                }

            default:
                return false;
        }
    }

    // Applies what the film told, as far as the ambush lets it: a client cannot hurt or rob its player in any other way.
    private void CommitAmbush()
    {
        if (_raid.Ambush is not { } ambush)
        {
            return;
        }

        foreach (double share in _blowsToCommit)
        {
            if (!ambush.TakeBlow(share))
            {
                Count(FunctionNames.TakeDamage);
                continue;
            }

            PlayerHitSource shown = new(0, null, null, RelevancePosition, RelevancePosition, default, _raid.GameData.Data.Names.BluntDamageTag);
            _ = _raid.PlayerDamage.Apply(_member, new PlayerHit(ArcDamageType.Blunt, _member.Vitals.Health * share, null), "ambush", shown);
        }

        _blowsToCommit = [];
        if (_robberyToCommit && !ambush.AskRobbery())
        {
            Count(FunctionNames.OnKnockoutServer);
        }

        _robberyToCommit = false;
        if (!ambush.TakeRobbery())
        {
            return;
        }

        _member.Inventory.Rob();
        _frames.InventoryChangedAt(InputFrame ?? 0);
    }
}
