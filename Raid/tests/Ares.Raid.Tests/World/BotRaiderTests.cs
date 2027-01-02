using Ares.Common.GameData;
using Ares.Raid.World;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>Tests for the base server-side bot raider lifecycle, pose updates, controller ticks, and emotes.</summary>
public sealed class BotRaiderTests
{
    [Fact]
    public void Spawn_and_despawn_track_bots_separately_from_real_players()
    {
        ScriptedPlayer player = new();
        RaidWorld raid = player.Raid;
        int initialPlayers = raid.Players.Count;

        RecordingController controller = new();
        BotRaider first = raid.SpawnBotRaider("Alpha", new Vector3D(100, 200, 300), new Rotator(0, 90, 0), controller);
        BotRaider second = raid.SpawnBotRaider("Bravo", new Vector3D(400, 500, 600));

        Assert.True(first.Id < 0);
        Assert.True(second.Id < 0);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(initialPlayers, raid.Players.Count);
        Assert.Equal(2, raid.BotRaiders.Count);
        Assert.Same(first, raid.BotRaider(first.Id));
        Assert.Same(second, raid.BotRaider(second.Id));
        Assert.Equal(1, controller.SpawnedCount);
        Assert.False(raid.Ended);

        Assert.Throws<ArgumentException>(() => raid.SpawnBotRaider("Clash", new Vector3D(0, 0, 0), id: player.Member.Id));
        Assert.Throws<ArgumentException>(() => raid.SpawnBotRaider("Dup", new Vector3D(0, 0, 0), id: first.Id));
        Assert.Throws<ArgumentException>(() => raid.SpawnBotRaider("   ", new Vector3D(0, 0, 0)));
        Assert.Throws<ArgumentException>(() => raid.SpawnBotRaider("Zero", new Vector3D(0, 0, 0), id: 0));

        Assert.True(raid.DespawnBotRaider(first.Id));
        Assert.True(first.Despawned);
        Assert.Equal(1, controller.DespawnedCount);
        Assert.Null(raid.BotRaider(first.Id));
        Assert.Single(raid.BotRaiders);
        Assert.False(raid.DespawnBotRaider(first.Id));
        Assert.Equal(initialPlayers, raid.Players.Count);
    }

    [Fact]
    public void Pose_updates_and_controller_ticks_run_on_raid_tick()
    {
        ScriptedPlayer player = new();
        RaidWorld raid = player.Raid;
        RecordingController controller = new();
        BotRaider bot = raid.SpawnBotRaider("Runner", new Vector3D(10, 20, 30), controller: controller);

        BotRaiderPose nextPose = new(
            new Vector3D(110, 220, 30),
            new Rotator(0, 45, 0),
            new Vector3D(350, 0, 0),
            CharacterStance.Crouch,
            LocoMode.Walking);

        Assert.True(raid.SetBotRaiderPose(bot.Id, nextPose));
        Assert.Equal(nextPose, bot.Pose);
        Assert.Equal(nextPose.Location, bot.Location);
        Assert.Equal(nextPose.Rotation, bot.Rotation);
        Assert.Equal(nextPose.Velocity, bot.Velocity);
        Assert.Equal(CharacterStance.Crouch, bot.Stance);
        Assert.Equal(LocoMode.Walking, bot.Locomotion);

        raid.Tick(player.Now + 1.0);
        Assert.Equal(1, controller.TickCount);
        Assert.Equal(player.Now + 1.0, controller.LastTickAt);

        Assert.False(raid.SetBotRaiderPose(-9999, nextPose));
    }

    [Fact]
    public void Triggering_and_ending_bot_emotes_mirrors_player_emote_state()
    {
        ScriptedPlayer player = new();
        RaidWorld raid = player.Raid;
        EmoteDefinition emote = raid.GameData.Emotes.List.First(candidate => candidate is { HasDuration: true, Synced: false, Duration: > 0 });
        BotRaider bot = raid.SpawnBotRaider("Emoter", new Vector3D(0, 0, 0));

        PlayerEmote first = raid.TriggerBotRaiderEmote(bot.Id, emote, EmoteQuickReplyState.Squad, player.Now)!;
        Assert.NotNull(first);
        Assert.Equal(1L, first.Activation);
        Assert.Same(emote, first.Emote);
        Assert.True(first.DirtyFlag);
        Assert.True(first.Active);
        Assert.Equal(EmoteQuickReplyState.Squad, first.QuickReply);
        Assert.NotNull(first.EndsAt);

        Assert.True(raid.EndBotRaiderEmote(bot.Id));
        Assert.False(bot.Emote!.Active);
        Assert.False(raid.EndBotRaiderEmote(bot.Id));

        PlayerEmote second = raid.TriggerBotRaiderEmote(bot.Id, emote, now: player.Now + 1.0)!;
        Assert.Equal(2L, second.Activation);
        Assert.False(second.DirtyFlag);
        Assert.True(second.Active);

        raid.Tick(player.Now + 1.0 + emote.Duration + 0.1);
        Assert.False(bot.Emote!.Active);

        Assert.Null(raid.TriggerBotRaiderEmote(-9999, emote));
    }

    private sealed class RecordingController : BotRaiderController
    {
        public int SpawnedCount { get; private set; }
        public int TickCount { get; private set; }
        public int DespawnedCount { get; private set; }
        public double LastTickAt { get; private set; }

        public override void OnSpawned(RaidWorld raid, BotRaider bot) => SpawnedCount++;

        public override void OnTick(RaidWorld raid, BotRaider bot, double now)
        {
            TickCount++;
            LastTickAt = now;
        }

        public override void OnDespawned(RaidWorld raid, BotRaider bot) => DespawnedCount++;
    }
}
