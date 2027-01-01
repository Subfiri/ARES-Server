using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>What the log says of a raider their own game kept in a state until they rolled.</summary>
public sealed class StuckWatchTests
{
    private const ulong Blocked = 1UL << WeaponProtocol.FireBlockedBit;

    private ScriptedPlayer _session = new(loadout: InventoryTests.StandardLoadout());
    private uint _frame;
    private double _at;
    private Vector3D _position;

    [Fact]
    public void A_roll_that_frees_blocked_hands_is_logged_once()
    {
        Ready();
        Move(StuckWatch.LeastTicks + 5, Blocked);
        Roll();
        string line = Assert.Single(Lines());
        Assert.Contains("hands blocked from frame", line, StringComparison.Ordinal);
        Assert.Contains("hands free after it", line, StringComparison.Ordinal);
        Assert.Contains("last held by nothing", line, StringComparison.Ordinal);

        Move(5, 0);
        Roll();
        Assert.Single(Lines());
    }

    [Fact]
    public void Neither_a_roll_nor_a_short_block_alone_is_logged()
    {
        Ready();
        Roll();
        Move(StuckWatch.LeastTicks / 2, Blocked);
        Roll();
        Move(StuckWatch.LeastTicks * 2, Blocked);
        Move(10, 0);
        Roll();
        Assert.Empty(Lines());
    }

    [Fact]
    public void The_log_names_what_held_the_raider_last()
    {
        Ready();
        ((IPlayerChannelsContext)_session.Channels).RideZipline(_frame + 1, ZiplineItemUseTests.Line(_position, -90));
        for (int tick = 0; tick < 30; tick++)
        {
            _position = _position with { Z = _position.Z - 25 };
            Move(1, 0);
        }

        Move(60, Blocked);
        Roll();
        Assert.Contains("last zipline on frame", Assert.Single(Lines()), StringComparison.Ordinal);
    }

    [Fact]
    public void A_roll_from_where_the_level_has_no_ground_is_logged()
    {
        Vector3D spawn = _session.Member.Spawn.Location;
        _session = new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), collision: ScriptedClient.Map(
            (spawn with { Z = spawn.Z - 11 }, new System.Numerics.Vector3(200, 200, 10)), (spawn with { Z = spawn.Z - 5000 }, new System.Numerics.Vector3(3000, 3000, 10))));
        Ready();
        Move(10, 0);
        for (int step = 0; step < 50; step++)
        {
            _position = _position with { X = _position.X + 10 };
            Move(1, 0);
        }

        Move(StuckWatch.LeastTicks + 20, 0);
        Roll();
        Assert.Contains("on no ground of the level", Assert.Single(Lines()), StringComparison.Ordinal);
    }

    private void Ready()
    {
        _session.Possess();
        (_frame, _at) = _session.Settle(30, 101);
        _position = _session.Member.Spawn.Location;
    }

    private void Roll()
    {
        Move(1, 0, MovementButtons.DodgeRoll, forward: 126);
        Move(1, 0);
        Assert.True(_session.Channels.SimulatedCharacter is { Roll: not null });
        Move(60, 0);
    }

    private void Move(int ticks, ulong weaponFlags, MovementButtons buttons = MovementButtons.None, sbyte forward = 0)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            _session.Input(_frame, _frame + 1, position: _position, weaponFlags: weaponFlags, forward: forward, buttons: buttons);
            _frame++;
            _session.Service(_at += PawnBlackboard.TickSeconds);
        }
    }

    private string[] Lines() => [.. _session.Raid.LifeLog.Events.Where(line => line.Contains(PlayerLifeLog.StuckUntilRoll, StringComparison.Ordinal))];
}
