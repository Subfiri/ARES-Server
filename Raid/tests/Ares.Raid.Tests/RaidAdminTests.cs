using Ares.Common.Control;
using Ares.Common.Control.Server;
using Ares.Raid.Tests.World;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Loot;

namespace Ares.Raid.Tests;

public sealed class RaidAdminTests
{
    [Theory]
    [InlineData("players")]
    [InlineData("PLAYERS")]
    [InlineData("teleport", "42", "1", "-2.5", "3e2")]
    [InlineData("teleport", "Alice", "1", "2", "3", "90")]
    [InlineData("teleport-to-loot", "42", "17")]
    [InlineData("teleport-to-loot", "42", "free-standing", "3")]
    [InlineData("spawn-loot", "42", "BP_SocketContainer_Rover_01")]
    [InlineData("spawn-item", "42", ItemTechnicalNames.HeavyAmmo)]
    [InlineData("spawn-item", "Alice", ItemTechnicalNames.HeavyAmmo, "30")]
    [InlineData("spawn-item", "42", "DA_Item_NoSuchItem")]
    [InlineData("spawn-arc", "wasp", "42")]
    [InlineData("spawn-arc", "WASP", "Alice")]
    [InlineData("spawn-arc", "Queen", "Alice", "25")]
    [InlineData("spawn-arc", "Wasp", "42", "12.5")]
    [InlineData("despawn-arcs")]
    [InlineData("arc-break", "0", "Thruster_L_01")]
    [InlineData("arc-break", "3", "5")]
    [InlineData("arc-kill", "0")]
    [InlineData("arc-alert", "0", "combat", "Alice")]
    [InlineData("arc-alert", "2", "Release")]
    [InlineData("arc-shoot", "0")]
    [InlineData("arc-shoot", "3", "Alice")]
    [InlineData("arc-lift", "0", "20")]
    [InlineData("arc-lift", "0", "20", "2.5", "30")]
    [InlineData("extract", "Alice")]
    [InlineData("vanish", "Alice")]
    [InlineData("vanish", "42", "OFF")]
    [InlineData("god", "Alice")]
    [InlineData("God", "42", "OFF")]
    [InlineData("damage", "42", "10")]
    [InlineData("damage", "Alice", "2.5", "thermal")]
    [InlineData("heal", "42")]
    [InlineData("heal", "Alice", "30")]
    [InlineData("down", "42")]
    [InlineData("KILL", "Alice")]
    [InlineData("revive", "42")]
    [InlineData("time-left", "0")]
    [InlineData("time-left", "605.5")]
    [InlineData("frigate-controls")]
    [InlineData("frigate-controls", "OFF")]
    public void Valid_commands_are_read(string name, params string[] arguments)
    {
        (AdminRequest? request, IReadOnlyList<string> problem) = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand(name, arguments));
        Assert.NotNull(request);
        Assert.Empty(problem);
        Assert.Equal(name.ToLowerInvariant(), request.Name);
    }

    [Theory]
    [InlineData("players", "42")]
    [InlineData("teleport", "42", "1", "2")]
    [InlineData("teleport", "42", "1", "2", "NaN")]
    [InlineData("teleport", "42", "1,5", "2", "3")]
    [InlineData("teleport-to-loot", "42", "-1")]
    [InlineData("teleport-to-loot", "42", "free", "1")]
    [InlineData("spawn-loot", "42", "NoSuchContainerClass")]
    [InlineData("spawn-item", "42")]
    [InlineData("spawn-item", "42", ItemTechnicalNames.HeavyAmmo, "-1")]
    [InlineData("spawn-item", "42", ItemTechnicalNames.HeavyAmmo, "1.5")]
    [InlineData("spawn-item", "42", ItemTechnicalNames.HeavyAmmo, "1", "2")]
    [InlineData("spawn-arc", "42", "wasp")]
    [InlineData("spawn-arc", "wasp")]
    [InlineData("spawn-arc", "wasp", "42", "0")]
    [InlineData("spawn-arc", "wasp", "42", "201")]
    [InlineData("spawn-arc", "wasp", "42", "far")]
    [InlineData("spawn-arc", "wasp", "42", "NaN")]
    [InlineData("spawn-arc", "wasp", "42", "20", "30")]
    [InlineData("despawn-arcs", "42")]
    [InlineData("frigate-controls", "maybe")]
    [InlineData("frigate-controls", "on", "42")]
    [InlineData("arc-break", "0")]
    [InlineData("arc-break", "-1", "Frame_01")]
    [InlineData("arc-kill", "wasp")]
    [InlineData("arc-alert", "0")]
    [InlineData("arc-alert", "0", "2")]
    [InlineData("arc-alert", "0", "angry", "Alice")]
    [InlineData("arc-shoot")]
    [InlineData("arc-shoot", "wasp")]
    [InlineData("arc-shoot", "0", "Alice", "now")]
    [InlineData("arc-lift", "0")]
    [InlineData("arc-lift", "0", "0")]
    [InlineData("arc-lift", "0", "20", "0")]
    [InlineData("arc-lift", "0", "20", "100")]
    [InlineData("arc-lift", "0", "20", "fast")]
    [InlineData("arc-lift", "0", "20", "3", "-5")]
    [InlineData("extract")]
    [InlineData("extract", "42", "now")]
    [InlineData("vanish")]
    [InlineData("vanish", "42", "maybe")]
    [InlineData("god")]
    [InlineData("god", "42", "maybe")]
    [InlineData("god", "42", "on", "now")]
    [InlineData("damage", "42")]
    [InlineData("damage", "42", "0")]
    [InlineData("damage", "42", "10", "laser")]
    [InlineData("damage", "42", "10", "Blunt", "head")]
    [InlineData("heal")]
    [InlineData("heal", "42", "-5")]
    [InlineData("heal", "42", "NaN")]
    [InlineData("time-left")]
    [InlineData("time-left", "-1")]
    [InlineData("time-left", "soon")]
    [InlineData("explode", "42")]
    [InlineData("down")]
    [InlineData("down", "42", "now")]
    [InlineData("kill")]
    [InlineData("kill", "42", "slowly")]
    [InlineData("revive", "42", "20")]
    public void Invalid_commands_explain_themselves(string name, params string[] arguments)
    {
        (AdminRequest? request, IReadOnlyList<string> problem) = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand(name, arguments));
        Assert.Null(request);
        Assert.NotEmpty(problem);
    }

    [Fact]
    public void Arguments_keep_their_values()
    {
        AdminRequest teleport = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("teleport", ["42", "1", "-2.5", "3e2", "90"])).Request!;
        AdminRequest free = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("teleport-to-loot", ["Alice", "free-standing", "3"])).Request!;
        LootContainerClass rover = LootSocketClasses.ServedClasses(TestGameData.Loot)[0];

        Assert.Equal(("42", new Vector3D(1, -2.5, 300), 90.0), (teleport.Player, teleport.Position!.Value, teleport.YawDegrees!.Value));
        Assert.Equal(("Alice", 3, (int?)null), (free.Player, free.FreeStanding!.Value, free.Container));
        AdminRequest item = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("spawn-item", ["Alice", ItemTechnicalNames.HeavyAmmo])).Request!;
        Assert.Equal(("Alice", ItemTechnicalNames.HeavyAmmo, (int?)1), (item.Player, item.Item, item.Quantity));
        Assert.Equal(30, RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("spawn-item", ["42", ItemTechnicalNames.HeavyAmmo, "30"])).Request!.Quantity);
        AdminRequest arc = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("spawn-arc", ["Wasp", "Alice"])).Request!;
        Assert.Equal(("Alice", Arcs.Wasp, (double?)null), (arc.Player, arc.Arc, arc.DistanceMetres));
        AdminRequest farArc = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("spawn-arc", ["Queen", "Alice", "30"])).Request!;
        Assert.Equal(("Alice", Arcs.Queen, (double?)30), (farArc.Player, farArc.Arc, farArc.DistanceMetres));
        AdminRequest alert = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("arc-alert", ["3", "ALERT"])).Request!;
        Assert.Equal(((string?)null, 3, ArcAlertWord.Alert), (alert.Player, alert.ArcIndex!.Value, alert.Alertness!.Value));
        AdminRequest shoot = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("arc-shoot", ["2", "Alice"])).Request!;
        Assert.Equal(("Alice", 2), (shoot.Player, shoot.ArcIndex!.Value));
        Assert.Equal(("Alice", (bool?)null), RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("vanish", ["Alice"])).Request! is { } toggle ? (toggle.Player, toggle.Vanished) : default);
        Assert.Equal(("42", (bool?)true), RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("vanish", ["42", "On"])).Request! is { } on ? (on.Player, on.Vanished) : default);
        AdminRequest god = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("god", ["Alice"])).Request!;
        Assert.Equal(("Alice", (bool?)true), (god.Player, god.GodMode));
        Assert.False(RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("god", ["42", "Off"])).Request!.GodMode);
        AdminRequest damage = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("damage", ["42", "12.5"])).Request!;
        Assert.Equal(("42", (double?)12.5, (ArcDamageType?)ArcDamageType.Blunt), (damage.Player, damage.Amount, damage.DamageType));
        AdminRequest shock = RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("damage", ["42", "1", "SHOCK"])).Request!;
        Assert.Equal(ArcDamageType.Shock, shock.DamageType);
        Assert.Equal((null, 7), (RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("heal", ["42"])).Request!.Amount,
            RaidAdmin.Parse(TestGameData.Loot, new AdminCommand("heal", ["42", "7"])).Request!.Amount));
        Assert.Same(rover, Assert.Single(RaidAdmin.Classes(TestGameData.Loot, rover.Container.Class)));
        Assert.Same(rover, Assert.Single(RaidAdmin.Classes(TestGameData.Loot, rover.Container.Class[(rover.Container.Class.LastIndexOf('.') + 1)..])));
    }

    [Fact]
    public async Task Commands_run_on_the_game_loop_and_report_players()
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Input(30, 33, position: session.Member.Spawn.Location);
        RaidAdmin admin = AdminCommands.For(session);

        AdminResult players = await AdminCommands.Run(admin, "players");
        AdminResult unknown = await AdminCommands.Run(admin, "teleport", "43", "0", "0", "0");
        AdminResult usage = await AdminCommands.Run(admin, "teleport", "42");
        AdminResult teleport = await AdminCommands.Run(admin, "teleport", "42", "1000", "2000", "300");
        AdminResult wasp = await AdminCommands.Run(admin, "spawn-arc", "wasp", "42");
        AdminResult despawn = await AdminCommands.Run(admin, "despawn-arcs");

        Assert.Equal(200, players.StatusCode);
        Assert.StartsWith("42 - Possessed at (", Assert.Single(players.Reply.Lines), StringComparison.Ordinal);
        Assert.Equal((404, AdminApi.PlayerNotFound), (unknown.StatusCode, unknown.Reply.Error));
        Assert.Equal((400, AdminApi.InvalidCommand), (usage.StatusCode, usage.Reply.Error));
        Assert.Equal(200, teleport.StatusCode);
        Assert.Equal(new Vector3D(1000, 2000, 300), session.Channels.CharacterPosition);
        Assert.Equal(200, wasp.StatusCode);
        Assert.StartsWith("Spawned ARC 0 (wasp) id 0x", Assert.Single(wasp.Reply.Lines), StringComparison.Ordinal);
        Assert.Equal((200, "Despawned 1 ARCs."), (despawn.StatusCode, Assert.Single(despawn.Reply.Lines)));
    }

    [Fact]
    public async Task Arc_shoot_targets_the_named_player_or_the_first_one()
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Input(30, 33, position: session.Member.Spawn.Location);
        RaidAdmin admin = AdminCommands.For(session);

        AdminResult none = await AdminCommands.Run(admin, "arc-shoot", "0");
        AdminResult wasp = await AdminCommands.Run(admin, "spawn-arc", "wasp", "42");
        AdminResult first = await AdminCommands.Run(admin, "arc-shoot", "0");
        AdminResult busy = await AdminCommands.Run(admin, "arc-shoot", "0");
        AdminResult second = await AdminCommands.Run(admin, "spawn-arc", "wasp", "42");
        AdminResult named = await AdminCommands.Run(admin, "arc-shoot", "1", "42");
        AdminResult stranger = await AdminCommands.Run(admin, "arc-shoot", "1", "43");
        AdminResult killed = await AdminCommands.Run(admin, "arc-kill", "0");
        AdminResult wreck = await AdminCommands.Run(admin, "arc-shoot", "0");

        Assert.Equal((404, "no_such_arc"), (none.StatusCode, none.Reply.Error));
        Assert.Equal(200, wasp.StatusCode);
        Assert.Equal((200, "ARC 0 fires a full pattern at 42."), (first.StatusCode, Assert.Single(first.Reply.Lines)));
        Assert.Equal((409, "arc_cannot_fire"), (busy.StatusCode, busy.Reply.Error));
        Assert.Equal(200, second.StatusCode);
        Assert.Equal((200, "ARC 1 fires a full pattern at 42."), (named.StatusCode, Assert.Single(named.Reply.Lines)));
        Assert.Equal((404, AdminApi.PlayerNotFound), (stranger.StatusCode, stranger.Reply.Error));
        Assert.Equal(200, killed.StatusCode);
        Assert.Equal((409, "arc_cannot_fire"), (wreck.StatusCode, wreck.Reply.Error));
    }

    [Fact]
    public async Task Arc_lift_says_how_to_get_on_and_takes_one_lift_at_a_time()
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Input(30, 33, position: session.Member.Spawn.Location);
        RaidAdmin admin = AdminCommands.For(session);

        AdminResult none = await AdminCommands.Run(admin, "arc-lift", "0", "20");
        _ = await AdminCommands.Run(admin, "spawn-arc", "wasp", "42");
        AdminResult lift = await AdminCommands.Run(admin, "arc-lift", "0", "20", "4", "30");
        AdminResult again = await AdminCommands.Run(admin, "arc-lift", "0", "20");
        _ = await AdminCommands.Run(admin, "arc-kill", "0");
        AdminResult wreck = await AdminCommands.Run(admin, "arc-lift", "0", "20");

        Assert.Equal((404, "no_such_arc"), (none.StatusCode, none.Reply.Error));
        Assert.Equal(200, lift.StatusCode);
        Assert.StartsWith("ARC 0 stands still now. In 10 s it goes 20 m up at 4 m/s, then 30 m ahead, stays 10 s and comes back: ", lift.Reply.Lines[0], StringComparison.Ordinal);
        Assert.StartsWith("To get on: teleport 42 ", lift.Reply.Lines[1], StringComparison.Ordinal);
        Assert.Equal((409, "arc_lifted"), (again.StatusCode, again.Reply.Error));
        Assert.Equal((409, "arc_wrecked"), (wreck.StatusCode, wreck.Reply.Error));
    }

    [Fact]
    public async Task Damage_and_heal_change_the_player_s_health_on_the_game_loop()
    {
        ScriptedPlayer early = new();
        RaidAdmin before = AdminCommands.For(early);
        AdminResult unpossessed = await AdminCommands.Run(before, "damage", "42", "10");
        Assert.Equal((409, "player_not_possessed"), (unpossessed.StatusCode, unpossessed.Reply.Error));

        ScriptedPlayer session = new();
        session.Possess();
        RaidAdmin admin = AdminCommands.For(session);

        AdminResult blunt = await AdminCommands.Run(admin, "damage", "42", "30");
        AdminResult thermal = await AdminCommands.Run(admin, "damage", "42", "69", "thermal");
        AdminResult partial = await AdminCommands.Run(admin, "heal", "42", "20");
        AdminResult full = await AdminCommands.Run(admin, "heal", "42");

        Assert.Equal((200, "42 took 30 Blunt damage on the body: health 100 -> 70, shield 0 -> 0."), (blunt.StatusCode, Assert.Single(blunt.Reply.Lines)));
        Assert.Equal((200, "42 took 69 Thermal damage on the body: health 70 -> 1, shield 0 -> 0."), (thermal.StatusCode, Assert.Single(thermal.Reply.Lines)));
        Assert.Equal((200, "42 healed by 20: health 21."), (partial.StatusCode, Assert.Single(partial.Reply.Lines)));
        Assert.Equal((200, "42 healed by 79: health 100."), (full.StatusCode, Assert.Single(full.Reply.Lines)));
        Assert.Equal(2, session.Raid.PlayerDamage.Events.Count);
    }

    [Fact]
    public async Task Down_revive_and_kill_change_the_player_s_life_state()
    {
        ScriptedPlayer session = new();
        session.Possess();
        RaidAdmin admin = AdminCommands.For(session);
        double maxDbno = session.Member.Vitals.DbnoMaxHealth;

        AdminResult revivedUp = await AdminCommands.Run(admin, "revive", "42");
        AdminResult down = await AdminCommands.Run(admin, "down", "42");
        AdminResult again = await AdminCommands.Run(admin, "down", "42");
        AdminResult revive = await AdminCommands.Run(admin, "revive", "42");
        AdminResult kill = await AdminCommands.Run(admin, "kill", "42");
        AdminResult killAgain = await AdminCommands.Run(admin, "kill", "42");
        AdminResult reviveDead = await AdminCommands.Run(admin, "revive", "42");

        Assert.Equal((409, "player_not_downed"), (revivedUp.StatusCode, revivedUp.Reply.Error));
        Assert.Equal((200, $"42 is down with {maxDbno:0.###} downed health: they bleed out unless revived."), (down.StatusCode, Assert.Single(down.Reply.Lines)));
        Assert.Equal((409, "player_not_alive"), (again.StatusCode, again.Reply.Error));
        Assert.Equal((200, "42 is revived with 20 health."), (revive.StatusCode, Assert.Single(revive.Reply.Lines)));
        Assert.Equal((200, "42 is dead."), (kill.StatusCode, Assert.Single(kill.Reply.Lines)));
        Assert.Equal((409, "player_dead"), (killAgain.StatusCode, killAgain.Reply.Error));
        Assert.Equal((409, "player_not_downed"), (reviveDead.StatusCode, reviveDead.Reply.Error));
        Assert.True(session.Member.Vitals.IsDead);
    }

    [Fact]
    public async Task Heal_refuses_a_player_who_is_downed_or_dead()
    {
        ScriptedPlayer session = new();
        session.Possess();
        RaidAdmin admin = AdminCommands.For(session);

        _ = await AdminCommands.Run(admin, "down", "42");
        AdminResult downed = await AdminCommands.Run(admin, "heal", "42");
        bool stayedDown = session.Member.Vitals.IsDbno;
        _ = await AdminCommands.Run(admin, "kill", "42");
        AdminResult dead = await AdminCommands.Run(admin, "heal", "42", "20");

        Assert.True(stayedDown);
        Assert.Equal((409, "player_downed", "The player is downed: revive them first."), (downed.StatusCode, downed.Reply.Error, Assert.Single(downed.Reply.Lines)));
        Assert.Equal((409, "player_dead"), (dead.StatusCode, dead.Reply.Error));
    }

    [Fact]
    public async Task God_says_what_is_on_and_the_damage_down_and_kill_commands_still_work()
    {
        ScriptedPlayer session = new();
        session.Possess();
        RaidAdmin admin = AdminCommands.For(session);
        PlayerVitals vitals = session.Member.Vitals;
        const string On = "42 is in god mode: nothing hurts, pushes or stuns them, except the damage, down and kill commands.";
        Assert.False(session.Member.Invulnerable);

        AdminResult on = await AdminCommands.Run(admin, "god", "42");
        Assert.True(session.Member.Invulnerable);
        AdminResult again = await AdminCommands.Run(admin, "god", "42", "on");
        Assert.True(session.Member.Invulnerable);
        AdminResult damage = await AdminCommands.Run(admin, "damage", "42", "30");
        AdminResult down = await AdminCommands.Run(admin, "down", "42");
        AdminResult whileDown = await AdminCommands.Run(admin, "god", "42", "on");
        Assert.True(vitals.IsDbno);
        AdminResult off = await AdminCommands.Run(admin, "god", "42", "off");
        Assert.False(session.Member.Invulnerable);
        _ = await AdminCommands.Run(admin, "god", "42", "on");
        AdminResult kill = await AdminCommands.Run(admin, "kill", "42");
        AdminResult dead = await AdminCommands.Run(admin, "god", "42", "on");

        Assert.Equal((200, On), (on.StatusCode, Assert.Single(on.Reply.Lines)));
        Assert.Equal((200, On), (again.StatusCode, Assert.Single(again.Reply.Lines)));
        Assert.Equal("42 took 30 Blunt damage on the body: health 100 -> 70, shield 0 -> 0.", Assert.Single(damage.Reply.Lines));
        Assert.Equal($"42 is down with {vitals.DbnoMaxHealth:0.###} downed health: in god mode they stay down until revived.", Assert.Single(down.Reply.Lines));
        Assert.Equal([On, "They are still down: revive gets them up."], whileDown.Reply.Lines);
        Assert.Equal((200, "42 is no longer in god mode."), (off.StatusCode, Assert.Single(off.Reply.Lines)));
        Assert.Equal((200, "42 is dead."), (kill.StatusCode, Assert.Single(kill.Reply.Lines)));
        Assert.Equal((409, "player_dead"), (dead.StatusCode, dead.Reply.Error));
    }

    [Fact]
    public async Task A_command_the_game_loop_does_not_take_in_time_is_reported_busy()
    {
        RaidAdmin admin = new(TestGameData.Loot, () => [], () => null, timeout: TimeSpan.FromMilliseconds(10));
        AdminResult result = await admin.RunAsync(new AdminCommand("players", []), TestContext.Current.CancellationToken);
        admin.RunPending();
        Assert.Equal((503, AdminApi.Busy), (result.StatusCode, result.Reply.Error));
    }
}
