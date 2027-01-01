using Ares.Common.Game;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World.Onboarding;

/// <summary>
/// A new player's first raid, up to where they walk around in it. Most of it runs on the Dam made to look like the onboarding's map, for
/// game data without that one.
/// </summary>
public sealed partial class OnboardingRaidTests
{
    private const string Folder = "/Game/Test/Onboarding";
    private const string Area = "PlayableAreaLimiter_1";
    private const string Elevator = "Elevator_1";
    private const string AmbushedDoor = "Door_1";
    private const string AmbushAnimation = "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_Onboarding_InteractionAnimation_DoorBreach_01";
    private const double StartYaw = -57.5;
    private const int TicksWalked = 60;

    private static readonly Vector3D s_start = new(200900, 209030, 150380);
    private static readonly LevelCopy s_static = new($"{Folder}/Level_Static", "Level_Static", "Instance_48", new Vector3D(200000, 200000, 150000));
    private static readonly LevelCopy s_dynamic = new($"{Folder}/Level_Dynamic", "Level_Dynamic", "Instance_49", new Vector3D(200000, 200000, 150000));
    private static readonly Lazy<RaidGameData> s_game = new(() => Game(RaidSettings.Default));

    [Fact]
    public void The_client_is_told_to_load_both_copies_and_the_character_waits_for_them()
    {
        ScriptedPlayer session = new(gameData: s_game.Value);
        session.Flush("start");
        session.Service(100.1);
        Assert.Equal([Load(s_static), Load(s_dynamic)], LoadCalls(session));

        // The map itself is there long before the copies.
        session.Call(FunctionNames.ServerNotifyHasLoadedInitialLevels, []);
        session.Service(100.2);
        session.ReportOwnCopy(s_static.Package, $"{Folder}/Instance_48");
        session.Service(100.3);
        Assert.Equal(DeliveryPhase.InitialLevelsPending, session.Channels.Phase);
        Assert.DoesNotContain(session.Sent, IsCharacter);

        session.ReportOwnCopy(s_dynamic.Package, $"{Folder}/Instance_49");
        session.Service(100.4);
        _ = Assert.Single(session.Sent, IsCharacter);
        Assert.Equal(2, LoadCalls(session).Count);
        Assert.Empty(session.Channels.TakeUnknownLevels());

        WorldActor character = session.Raid.State.Actor(session.Player.Pawn);
        Assert.Equal((s_start, StartYaw), (character.Location, Math.Round(character.Rotation.Yaw, 6)));
    }

    [Fact]
    public void The_character_also_waits_for_the_map_when_the_copies_come_first()
    {
        ScriptedPlayer session = new(gameData: s_game.Value);
        session.Flush("start");
        session.Service(100.1);
        ShowCopies(session);
        session.Service(100.2);
        Assert.DoesNotContain(session.Sent, IsCharacter);

        session.Call(FunctionNames.ServerNotifyHasLoadedInitialLevels, []);
        session.Service(100.3);
        _ = Assert.Single(session.Sent, IsCharacter);
    }

    [Fact]
    public void A_copy_is_known_by_its_name_alone_and_other_levels_stay_unknown()
    {
        ScriptedPlayer session = new(gameData: s_game.Value);
        session.Flush("start");
        IPlayerChannelsContext context = session.Channels;
        session.ReportVisible(($"{Folder}/Instance_48", true, true), ($"{Folder}/Instance_50", true, true));

        Assert.True(context.LevelVisible(s_static.Package));
        Assert.False(context.LevelVisible(s_dynamic.Package));
        Assert.Equal($"player 42: {Folder}/Instance_50", Assert.Single(session.Channels.TakeUnknownLevels()));
        session.ReportVisible(($"{Folder}/Instance_48", false, true));
        Assert.False(context.LevelVisible(s_static.Package));
    }

    [Fact]
    public void Objects_in_a_copy_go_by_the_name_the_client_has_it_under()
    {
        ScriptedPlayer session = Join(s_game.Value);

        ulong area = session.Raid.Imports.PlayableAreaGuid;
        ChannelBunch named = Assert.Single(session.Sent, bunch => bunch.PackageExports && Records(bunch).ContainsKey(area));
        Assert.Equal($"{Folder}/Instance_48/{LevelCopyNames.World(s_static)}/PersistentLevel/{Area}", PathOf(Records(named), area));
        _ = Assert.Single(session.Sent, bunch => bunch is { Channel: ChannelLayout.PlayableArea, Opened: true });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_log_tells_whether_the_client_finds_the_objects_in_a_copy(bool fails)
    {
        ScriptedPlayer session = Join(s_game.Value);
        if (fails)
        {
            session.Channels.ActorChannelFailed(ChannelLayout.PlayableArea);
        }

        session.Service(session.Now + 1);
        string area = $"{Folder}/Instance_48.{LevelCopyNames.World(s_static)}:PersistentLevel.{Area}";
        string answer = fails
            ? $"player 42: does NOT find {area}: the names of the objects in the level copies are wrong"
            : $"player 42: finds {area}: the names of the objects in the level copies are right";
        Assert.Equal(fails, session.Raid.LevelCopyEvents.Contains(answer));
        session.Service(session.Now + 5);
        session.Service(session.Now + 5);

        Assert.Equal(
            [
                $"player 42: told to load {s_static.Package}.Level_Static as Instance_48",
                $"player 42: told to load {s_dynamic.Package}.Level_Dynamic as Instance_49",
                $"player 42: shows {Folder}/Instance_48 and {Folder}/Instance_49",
                answer,
            ],
            session.Raid.LevelCopyEvents.Take());
    }

    [Fact]
    public void The_log_tells_which_copy_never_came()
    {
        ScriptedPlayer session = new(gameData: s_game.Value);
        session.Flush("start");
        session.Service(100.1);
        session.ReportOwnCopy(s_static.Package, $"{Folder}/Instance_48");
        session.Service(131);
        session.Service(162);

        Assert.Equal($"player 42: still does not show {Folder}/Instance_49", Assert.Single(session.Raid.LevelCopyEvents.Take().Skip(2)));
    }

    [Fact]
    public void The_character_is_the_one_of_that_raid_and_the_client_can_make_its_calls()
    {
        ScriptedPlayer session = Join(s_game.Value);
        RaidWorld raid = session.Raid;

        ChannelBunch open = Assert.Single(session.Sent, IsCharacter);
        BitReader reader = new(open.Payload, open.PayloadBits);
        _ = MustMapGuids.Read(reader);
        Assert.Equal(session.Player.Pawn, NetGuid.Read(reader));
        ulong archetype = NetGuid.Read(reader);
        Assert.Equal(raid.Imports.Archetypes[PlayerClasses.OnboardingPawn.Class], archetype);
        Assert.EndsWith("/Default__BP_PioneerCharacter_Onboarding_C", PathOf(raid.Imports.Exports.Records, archetype));
        Assert.DoesNotContain(PlayerClasses.Pawn.Class, raid.Imports.Archetypes.Keys);

        Blow(session, 0.2);
        Assert.Equal(1, session.Channels.IgnoredCalls[FunctionNames.TakeDamage]);

        Assert.Equal(PlayerClasses.Pawn.Class, new ScriptedPlayer().Raid.State.PawnClass);
    }

    [Fact]
    public void The_door_is_breached_in_five_seconds_and_gone_fourteen_later()
    {
        ScriptedPlayer session = Join(s_game.Value);
        RaidWorld raid = session.Raid;
        Door door = Assert.Single(raid.Doors.Doors);
        double at = ShowDoor(session);
        IReadOnlyDictionary<ulong, ObjectExport> named = session.Sent.Where(bunch => bunch.PackageExports).Select(Records).First(records => records.ContainsKey(door.Breach));
        Assert.StartsWith($"{LevelCopyNames.Package(s_dynamic)}/{s_dynamic.WorldName}/PersistentLevel/{AmbushedDoor}/", PathOf(named, door.Breach), StringComparison.Ordinal);

        double breached = Breach(session, at);
        Assert.Equal(at + 6, breached, 6);
        Assert.True(raid.Ambush!.Breached);
        Assert.True(raid.DoorStates.Present(door.Index));

        session.Service(breached + 13.9);
        Assert.DoesNotContain(session.Sent, bunch => bunch.CloseReason == Bunches.Destroyed);
        session.Service(breached + 14.3);
        session.Service(breached + 14.4);
        Assert.True(raid.DoorStates.Removed(door.Index));
        Assert.False(raid.DoorStates.Usable(door.Index));
        ChannelBunch closed = Assert.Single(session.Sent, bunch => bunch.CloseReason == Bunches.Destroyed);
        Assert.Equal(raid.Channels.Doors.Channel(door.Index), closed.Channel);

        // It is told once.
        session.Service(breached + 20);
        session.Service(breached + 21);
        Assert.Single(session.Sent, bunch => bunch.CloseReason == Bunches.Destroyed);
    }

    [Fact]
    public void The_film_of_the_ambush_hurts_and_robs_the_player_only_after_the_breach_and_once()
    {
        ScriptedPlayer session = Join(s_game.Value);
        RaidInventory inventory = session.Member.Inventory;
        double at = ShowDoor(session);
        foreach (double share in OnboardingClasses.AmbushBlows)
        {
            Blow(session, share);
        }

        Rob(session);
        session.Service(at += 0.1);
        Assert.Equal((4, 1), (Ignored(FunctionNames.TakeDamage), Ignored(FunctionNames.OnKnockoutServer)));
        Assert.Equal(session.Member.Vitals.MaxHealth, session.Member.Vitals.Health);
        Assert.Equal(3, Carried(session.Member).Count());

        double breached = Breach(session, at);
        Blow(session, 0.9);
        Blow(session, -0.2);
        Assert.Equal((6, session.Member.Vitals.MaxHealth), (Ignored(FunctionNames.TakeDamage), session.Member.Vitals.Health));

        Rob(session);
        Assert.Empty(Carried(session.Member));
        Assert.All((int[])[inventory.Backpack, inventory.Belt, inventory.Auxiliary], container => Assert.All(inventory.Containers[container].Items, Assert.Null));
        foreach (double share in OnboardingClasses.AmbushBlows)
        {
            Blow(session, share);
        }

        double left = session.Member.Vitals.MaxHealth * 0.8 * 0.7 * 0.35 * 0.7;
        Assert.Equal(left, session.Member.Vitals.Health, 3);
        Assert.Equal(6, Ignored(FunctionNames.TakeDamage));

        // What the player has picked up since stays theirs, and no blow lands twice.
        ContainerItem found = new(checked((ushort)TestGameData.Data.Items.ByTechnicalName["DA_Item_LightAmmo"].UsableIndex), Guid.NewGuid(), 5, 1);
        Assert.Equal(5, inventory.PickUp(found));
        Rob(session);
        Blow(session, 0.3);
        session.Service(breached + 1);
        Assert.Equal((7, 2), (Ignored(FunctionNames.TakeDamage), Ignored(FunctionNames.OnKnockoutServer)));
        Assert.Equal(left, session.Member.Vitals.Health, 3);
        Assert.Equal(["DA_Item_LightAmmo x5 1 q0"], Carried(session.Member));
        Assert.Equal(PlayerStateStatus.Alive, session.Member.Vitals.Status);
        return;

        int Ignored(string call) => session.Channels.IgnoredCalls.GetValueOrDefault(call);
    }

    /// <summary>The player lies on the ground in the film; a frame of their character, which stands on the server, would end that.</summary>
    [Fact]
    public void No_frame_stands_the_player_up_before_the_film_of_the_ambush_is_over()
    {
        double film = TestGameData.Data.Movement.InteractNodeContainers.Single(container => container.Path.StartsWith(AmbushAnimation, StringComparison.Ordinal))
            .Animations.Single(animation => animation.Type == InteractionAnimationType.DetachmentSuccess).Length!.Value;
        Assert.Equal(26.67, film, 2);
        ScriptedPlayer session = Join(s_game.Value);
        double breached = Breach(session, ShowDoor(session));
        int frames = session.Channels.BlackboardFrames;
        uint input = 33;
        Rob(session);
        Blow(session, OnboardingClasses.AmbushBlows[0]);

        for (double after = 0.5; after < film; after += 0.5)
        {
            Send(after);
            Assert.Equal(frames, session.Channels.BlackboardFrames);
        }

        // Then the frames go on, and the first one shows that the player has nothing left.
        for (double after = film + 0.1; after < film + 1; after += 0.1)
        {
            Send(after);
        }

        Assert.True(session.Channels.BlackboardFrames > frames);
        return;

        void Send(double after)
        {
            session.Input(input, input + 1, position: s_start);
            input++;
            session.Service(breached + after);
        }
    }

    /// <summary>The client's breach can end a moment before the server's.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_player_who_is_robbed_during_the_breach_loses_their_things_once_it_succeeds(bool succeeds)
    {
        ScriptedPlayer session = Join(s_game.Value);
        Door door = Assert.Single(session.Raid.Doors.Doors);
        double at = ShowDoor(session);
        session.Service(at);
        session.Input(30, 33, door.Breach, door.Breach, s_start);
        session.Service(at + 5.9);
        Rob(session);
        Assert.Equal(3, Carried(session.Member).Count());

        if (!succeeds)
        {
            session.Raid.DoorStates.CancelBreach(door.Index);
            session.Service(at + 5.95);
            Assert.True(session.Raid.DoorStates.StartBreach(door.Index, at + 5.95, 0));
        }

        session.Service(at + 7);
        session.Service(at + 7.1);
        Assert.True(session.Raid.Ambush!.Breached);
        session.Input(33, 36, focus: door.Breach, position: s_start);
        Assert.Equal(succeeds ? 0 : 3, Carried(session.Member).Count());
    }

    [Fact]
    public void Other_raids_have_no_ambush_and_their_characters_no_such_calls()
    {
        RaidWorld raid = new ScriptedPlayer().Raid;

        Assert.Null(raid.Ambush);
        NetFieldTable fields = raid.State.Replication.Calls().Fields(raid.State.PawnClass);
        Assert.DoesNotContain(Enumerable.Range(0, fields.Count).Select(fields.FieldAt), field => field.Name is FunctionNames.TakeDamage or FunctionNames.OnKnockoutServer);
    }

    [Fact]
    public void The_client_neither_shows_nor_hears_the_time_left()
    {
        ScriptedPlayer session = Join(s_game.Value);
        const string Tags = $"{PropertyNames.StageInfo}.{PropertyNames.Tags}";

        GameplayTagContainer tags = Assert.IsType<GameplayTagContainer>(session.Raid.State.GameState.Properties[Tags]);
        Assert.Equal(new GameplayTag("GameMode.Stage.HideTimer"), Assert.Single(tags.Tags));
        ScriptedPlayer other = new();
        Assert.DoesNotContain(Tags, other.Raid.State.GameState.Properties.Keys);

        Assert.True(session.Operator.SetTimeLeft(297));
        for (int step = 1; step < 5; step++)
        {
            session.Service(session.Now + (step * 0.1));
        }

        Assert.DoesNotContain(session.Sent, bunch => bunch.PackageExports && Records(bunch).ContainsKey(session.Player.Announcements));
    }

    [Fact]
    public void The_character_wears_the_onboarding_look_and_not_the_players_own()
    {
        DefaultAppearance defaults = CharacterDefaults.Appearance;
        PlayerAppearance own = new(42, defaults.RegistryHash, [1, 2, 3]);
        ScriptedPlayer session = Join(s_game.Value, own);
        WorldState state = session.Raid.State;

        Dictionary<string, object?> look = new PropertyCodec(new ValueCodec(GameReplication.Catalog, [], new Dictionary<ulong, string>()))
            .Decode(new PropertyLayout(GameReplication.Catalog, defaults.ComponentClass), state.AppearanceContent(session.Player, own).Content, swapActorRoles: false);
        Assert.Equal([PropertyNames.IsActive, PropertyNames.IsOnboardingCharacter, PropertyNames.Replicates], look.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(true, look[PropertyNames.IsOnboardingCharacter]);

        // A look the player picks meanwhile stays at home, too.
        PlayerAppearance changed = own with { SkinIndices = [4, 5] };
        Assert.True(session.Worlds.UpdateAppearance(session.Principal.MatchId, changed));
        session.Service(session.Now + 1);
        BitWriter selection = new();
        state.SkinSelectionContent(session.Player, changed).Write(selection);
        Assert.DoesNotContain(session.Sent, bunch => bunch.PayloadBits == selection.Length && bunch.Payload.AsSpan().SequenceEqual(selection.ToArray()));
    }

    [Fact]
    public void The_player_starts_with_the_items_of_the_map()
    {
        ScriptedPlayer session = new(gameData: s_game.Value);

        Assert.Equal(["DA_Item_HealingHoT_Small x2 1 q0", "DA_Item_LightAmmo x87 1 q0", "DA_Item_Pistol_01 x1 0.99 q0"], Carried(session.Member));
        Assert.Empty(session.Member.Loadout.Items);
        session.Worlds.Prepare(session.Principal.MatchId, [42]);
    }

    [Fact]
    public void The_raid_is_for_one_player_and_ends_without_experience_when_they_leave()
    {
        ScriptedPlayer session = Join(s_game.Value);
        RaidWorld raid = session.Raid;
        _ = Assert.Throws<WorldPreparationException>(() => session.Worlds.Join(raid.MatchId, [43]));
        _ = Assert.Throws<WorldPreparationException>(() => new RaidWorlds(s_game.Value, () => 0).Prepare("other", [42, 43]));
        Assert.False(raid.Ended);

        session.Now += 600;
        session.Channels.Closed();

        Assert.True(raid.Ended);
        Assert.False(session.Worlds.AcceptingPlayers(raid.MatchId));
        PlayerRaidEnd end = Assert.IsType<PlayerRaidEnd>(session.Worlds.Result(raid.MatchId, 42));
        Assert.Equal(RaidOutcomes.Lost, end.Outcome);
        Assert.Equal(0, end.Experience);
        Assert.Empty(session.Member.Experience.Report.Entries);
    }

    [Fact]
    public void The_player_leaves_with_the_elevator_and_goes_back_to_the_menu_without_an_end_of_round()
    {
        ScriptedPlayer session = Join(s_game.Value);
        RaidWorld raid = session.Raid;
        ExtractionPoint point = Assert.Single(raid.Extraction.Points);
        ExtractionPointModel model = point.Model;
        (double x, double y, double z) = point.Placement.Rotation.Rotate(model.ZoneLocation);
        Vector3D inside = new(point.Placement.Location.X + x, point.Placement.Location.Y + y, point.Placement.Location.Z + z);
        ulong summon = ButtonOf(point, ExtractionButtonRole.Summon);
        ulong descend = ButtonOf(point, ExtractionButtonRole.Descend);
        uint frame = 30;

        // The client finds the buttons in its copy of the level.
        double at = 101;
        Step(at, summon);
        Step(at += 0.5, summon);
        Step(at += 0.5, summon);
        IReadOnlyDictionary<ulong, ObjectExport> named = session.Sent.Where(bunch => bunch.PackageExports).Select(Records).First(records => records.ContainsKey(summon));
        Assert.StartsWith($"{LevelCopyNames.Package(s_dynamic)}/{s_dynamic.WorldName}/PersistentLevel/{Elevator}/", PathOf(named, summon), StringComparison.Ordinal);

        // It takes its time as in every raid.
        Step(at += 0.5, summon, press: true);
        ExtractionCall summoned = Assert.IsType<ExtractionCall>(raid.ExtractionStates.Get(0).Call);
        double ready = at + (summoned.EndsAt(model) - summoned.PressedAt) + raid.GameData.Settings.ExtractionReadySeconds;
        Step(ready - 0.1, descend);
        Assert.Equal(ExtractionState.Arriving, raid.ExtractionStates.Get(0).State);
        Step(ready + 0.1, descend);
        Assert.Equal(ExtractionState.Ready, raid.ExtractionStates.Get(0).State);

        Step(at = ready + 1, descend, press: true);
        double closed = at + model.Buttons.First(button => button.Role == ExtractionButtonRole.Descend).AlignmentSeconds + model.Settings.ExtractionHoldSeconds + model.DoorsSeconds;
        Step(closed - model.DoorsSeconds + 0.1, descend);
        Assert.Equal(ExtractionState.Closing, raid.ExtractionStates.Get(0).State);
        session.Sent.Clear();
        Step(closed + 0.1, descend);

        List<(string Name, Dictionary<string, object?> Parameters)> calls = DepartureTests.Calls(session);
        Assert.Equal([FunctionNames.ClientNotifyExtracted, FunctionNames.ClientSetOptionManagerBoolOption], calls.Select(call => call.Name));
        Assert.Equal((new GameplayTag(OnboardingExit.CompletedOption), true), (calls[1].Parameters[PropertyNames.OptionTag], calls[1].Parameters[PropertyNames.NewValue]));
        PlayerRaidEnd end = Assert.IsType<PlayerRaidEnd>(session.Member.End);
        Assert.Equal((RaidOutcomes.Extracted, 0L), (end.Outcome, end.Experience));
        Assert.NotEmpty(end.Items);

        Step(closed + 0.5, descend);
        Assert.Equal(2, DepartureTests.Calls(session).Count);
        Step(closed + 0.7, descend);
        Step(closed + 30, descend);
        AssertSentBack(session, 2, OnboardingExit.Done);
        return;

        void Step(double time, ulong focus, bool press = false)
        {
            session.Service(time);
            session.Input(frame, frame += 3, press ? focus : null, focus, inside);
        }
    }

    [Fact]
    public void A_player_who_dies_goes_back_to_the_menu_with_nothing()
    {
        ScriptedPlayer session = Join(s_game.Value);
        session.Sent.Clear();

        session.Member.Vitals.Kill(PlayerDeathCause.Abandoned);
        for (int step = 1; step < 12; step++)
        {
            session.Service(101 + (step * 0.2));
        }

        AssertSentBack(session, 0, OnboardingExit.Lost);
        Assert.Equal(RaidOutcomes.Lost, session.Member.End?.Outcome);
    }

    [Fact]
    public void The_elevator_is_never_shut_down()
    {
        ScriptedPlayer session = Join(s_game.Value);
        RaidWorld raid = session.Raid;
        Assert.NotEmpty(new ScriptedPlayer().Raid.Shutdowns.All);

        Assert.True(session.Operator.SetTimeLeft(1));
        session.Service(session.Now + 1.5);

        Assert.Empty(raid.Shutdowns.All);
        Assert.Equal(ExtractionState.Closed, raid.ExtractionStates.Get(0).State);
        Assert.False(raid.Ended);
    }

    [Fact]
    public void The_raid_starts_at_its_beginning_whatever_the_operator_set()
    {
        ScriptedPlayer session = new(gameData: Game(RaidSettings.Default with { StartElapsedSeconds = 900 }));

        Assert.Equal(session.Raid.Timer.Length - session.Raid.Timer.GracePeriod, session.Raid.Timer.DisplayedTimeLeft(session.Now), 6);
        Assert.Equal(0, session.Raid.WorldSeconds(session.Now), 6);
    }

    [Fact]
    public void Only_the_way_the_player_goes_is_in_the_raid()
    {
        ScriptedPlayer session = Join(s_game.Value);
        RaidWorld raid = session.Raid;

        Assert.NotEmpty(TestGameData.Dam.Doors);
        Assert.Equal(s_dynamic.Package, Assert.Single(raid.Doors.Doors).Cell);
        Assert.Single(raid.Extraction.Points);
        Assert.Empty(raid.Loot.Containers);
        Assert.NotNull(Assert.Single(raid.Pickups.All).InLevel);
        MapData withContainers = TestGameData.Dam.With(content => content with { Onboarding = raid.GameData.Map.Onboarding });
        Assert.NotEmpty(withContainers.PlacedLoot);
        Assert.Equal(withContainers.PlacedLoot, OnboardingMap.Usable(withContainers).PlacedLoot);
        Assert.Null(raid.Lighting);
        Assert.Empty(raid.ActiveDataLayers);
        Assert.DoesNotContain(raid.StaticActors, actor => actor.Channel == ChannelLayout.DataLayers);
        Assert.Equal(new GameplayTag("GameMode.OnboardingArray"),
            raid.State.Actor(session.Player.Controller).Properties[$"{PropertyNames.GameModeInfo}.{PropertyNames.Identifier}"]);

        // What the client presses there is unknown to the raid, which goes on.
        double at = session.Now;
        for (uint frame = 33; frame < 60; frame += 3)
        {
            session.Input(frame - 3, frame, press: 0x200001 + frame, focus: 0x200001 + frame, position: s_start);
            session.Raid.Tick(at += 0.1);
            session.Service(at);
        }

        Assert.False(raid.Ended);
        Assert.Equal(DeliveryPhase.Possessed, session.Channels.Phase);
    }

    [RealDataFact]
    public void The_player_of_the_real_map_spawns_at_its_start_and_walks()
    {
        string copies = Path.Combine(RealGameData.Directory!, MapTables.LevelCopies(GameNames.Maps.Onboarding));
        Assert.SkipUnless(File.Exists(copies), "The game data was extracted without the onboarding raid.");
        GameDataSet data = GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(GameNames.Maps.Onboarding));
        RaidGameData game = new(data, data.Map(GameNames.Maps.Onboarding), ShippedContent.Value);
        MapCollision collision = MapCollisionLoader.Load(RealGameData.Directory!, GameNames.Maps.Onboarding, out string? problem)!;
        Assert.Null(problem);
        ScriptedPlayer session = Join(game, collision: collision);

        Assert.Equal(
            [
                ("/Game/Pioneer/Maps/Onboarding/LI_Onboarding_01_Static.LI_Onboarding_01_Static", new Vector3D(200000, 200000, 150000), "Instance_48"),
                ("/Game/Pioneer/Maps/Onboarding/LI_Onboarding_01_Dynamic.LI_Onboarding_01_Dynamic", new Vector3D(200000, 200000, 150000), "Instance_49"),
            ],
            LoadCalls(session));
        Assert.Equal("/Game/Pioneer/Maps/Onboarding/OnboardingArray", session.Raid.Welcome.MapPackage);
        Assert.Equal(["DA_Item_HealingHoT_Small x2 1 q0", "DA_Item_LightAmmo x87 1 q0", "DA_Item_Pistol_01 x1 0.99 q0"], Carried(session.Member));
        Vector3D start = Assert.Single(game.Map.PlayerStarts).RootLocation;
        Assert.Equal(start, session.Member.Spawn.Location);

        double at = session.Now;
        uint frame = 30;
        Walk(TicksWalked, 0);
        CharacterState standing = session.Channels.SimulatedCharacter!.Value;
        Assert.InRange(start.Z - standing.Position.Z, 60, 200);
        Walk(TicksWalked, 126);
        CharacterState walked = session.Channels.SimulatedCharacter!.Value;
        Assert.InRange(Math.Sqrt(Math.Pow(walked.Position.X - standing.Position.X, 2) + Math.Pow(walked.Position.Y - standing.Position.Y, 2)), 100, 1200);
        Assert.InRange(walked.Position.Z - standing.Position.Z, -150, 150);
        Assert.False(session.Member.Vitals.IsDead);
        return;

        void Walk(int ticks, sbyte forward)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                Vector3D position = session.Channels.SimulatedCharacter is null ? start with { Z = start.Z - PlayerStartCapsule.Group.HalfHeight } : session.NextPosition;
                session.Input(frame, frame + 1, position: position, forward: forward);
                frame++;
                session.Raid.Tick(at += PawnBlackboard.TickSeconds);
                session.Service(at);
            }
        }
    }

    // The Dam with a level script, a start and an area like the onboarding's, and without what lights it.
    private static RaidGameData Game(RaidSettings settings, string? pickupCell = null, Func<OnboardingRaid, OnboardingRaid>? change = null) => new(TestGameData.Data, TestGameData.Dam.With(content => content with
    {
        World = content.World with { WorldDataLayersActorName = null },
        LevelCopies = [s_static, s_dynamic],
        PlayableAreas = [content.PlayableAreas[0] with { Level = s_static.Package, Actor = Area, Tags = [] }],
        PlayerStarts = [new PlayerStart("EmbarkPlayerStart_1", PlayerStartClassNames.Placed, [], "CollisionCapsule", s_start, new Rotator(0, StartYaw, 0), [], null)],
        DataLayers = [],
        LightingScenarios = [],
        RoundLightingGroups = [],
        ArcSpawnNodes = [],
        Doors = [.. content.Doors, new DoorPlacement(s_dynamic.Package, AmbushedDoor) { StartAsSealed = true }],
        Hatches = [],
        PowerCircuits = [],
        PowerGenerators = [],
        PowerStations = [],
        ExtractionPoints = [content.ExtractionPoints[0] with { Cell = s_dynamic.Package, Actor = Elevator }],
        SignalCircuits = [],
        HiddenBunker = null,
        PlacedLoot = [],
        Onboarding = (change ?? (raid => raid))(Raid(pickupCell ?? s_dynamic.Package)),
    }), ShippedContent.Value, settings);

    private static OnboardingRaid Raid(string pickupCell) => new(
        [Item("DA_Item_Pistol_01", 1, 0.99), Item("DA_Item_LightAmmo", 87, 1), Item("DA_Item_HealingHoT_Small", 2, 1)],
        new OnboardingLook([], [], []), 3.5, [], new AmbushDoor(s_dynamic.Package, AmbushedDoor,
            new BunkerInteraction(StandardInteractionType.Hold, 5, DoorClasses.BreachAlignmentSeconds, AmbushAnimation), false, 14, "Blocker_1", default, default, 800), [],
        new RooftopRaider(s_dynamic.Package, OnRoof, RooftopRaiderClasses.Blueprint, default, default, [], 100, "", 15, 0.5, 3, 3.2, 12, 3.3, 66),
        [new PlacedPickup(pickupCell, PlacedDuck, s_start, default, TestGameData.RubberDuck.DataAsset, 1)]);

    private static StartingItem Item(string name, int amount, double durability) => new(TestGameData.Data.Items.ByTechnicalName[name].DataAsset, amount, durability, 0);

    // A player whose client has loaded everything and controls its character.
    private static ScriptedPlayer Join(RaidGameData game, PlayerAppearance? appearance = null, MapCollision? collision = null)
    {
        ScriptedPlayer session = new(gameData: game, appearance: appearance, collision: collision);
        session.Flush("start");
        session.Service(100.1);
        session.Call(FunctionNames.ServerNotifyHasLoadedInitialLevels, []);
        ShowCopies(session);
        session.Service(100.2);
        session.Call(FunctionNames.ServerAcknowledgePossession, new Dictionary<string, object?> { [PropertyNames.P] = session.Player.Pawn });
        session.Input(0, 30);
        for (int step = 3; step < 10; step++)
        {
            session.Service(100 + (step * 0.1));
        }

        Assert.Equal(DeliveryPhase.Possessed, session.Channels.Phase);
        return session;
    }

    private static void ShowCopies(ScriptedPlayer session)
    {
        foreach (LevelCopy copy in session.Raid.GameData.Map.LevelCopies)
        {
            session.ReportOwnCopy(copy.Package, LevelCopyNames.Package(copy));
        }
    }

    // Waits until the client has the door.
    private static double ShowDoor(ScriptedPlayer session)
    {
        double at = 101;
        for (int step = 0; step < 6; step++)
        {
            session.Service(at += 0.1);
        }

        return at;
    }

    // The player breaches the door from its press at a time on, and the time it is through.
    private static double Breach(ScriptedPlayer session, double at)
    {
        Door door = Assert.Single(session.Raid.Doors.Doors);
        session.Service(at);
        session.Input(30, 33, door.Breach, door.Breach, s_start);
        double through = at + DoorClasses.BreachAlignmentSeconds + 5;
        session.Service(through - 0.05);
        Assert.True(session.Raid.DoorStates.Breaching(door.Index));
        session.Service(through);
        Assert.False(session.Raid.DoorStates.Barricaded(door.Index));
        return through;
    }

    // The client's film of the ambush tells of a blow, and that the player is robbed.
    private static void Blow(ScriptedPlayer session, double share) =>
        session.PawnCall(FunctionNames.TakeDamage, new Dictionary<string, object?> { [PropertyNames.DamageMultiplier] = share });

    private static void Rob(ScriptedPlayer session) => session.PawnCall(FunctionNames.OnKnockoutServer, new Dictionary<string, object?> { [PropertyNames.DoorRef] = 0UL });

    private static ulong ButtonOf(ExtractionPoint point, ExtractionButtonRole role) => point.Buttons[point.Model.Buttons.ToList().FindIndex(button => button.Role == role)];

    // The client's calls end with the way back to the menu, sent once, and tell it nothing of an end of round.
    private static void AssertSentBack(ScriptedPlayer session, int before, StringTableText reason)
    {
        List<(string Name, Dictionary<string, object?> Parameters)> calls = DepartureTests.Calls(session);
        Assert.Equal([FunctionNames.ClientClearReconnectData, FunctionNames.ClientReturnToMainMenuWithTextReason], calls.Skip(before).Select(call => call.Name));
        Assert.Equal(reason, calls[^1].Parameters[PropertyNames.ReturnReason]);
    }

    private static bool IsCharacter(ChannelBunch bunch) => bunch is { Channel: ChannelLayout.Pawn, Opened: true };

    private static (string, Vector3D, string) Load(LevelCopy copy) => ($"{copy.Package}.{copy.WorldName}", copy.Location, copy.InstanceName);

    // The levels the client was told to load, in order.
    private static List<(string Level, Vector3D Location, string Name)> LoadCalls(ScriptedPlayer session)
    {
        RpcCodec calls = session.Raid.State.Replication.Calls(session.Raid.State.Objects([session.Player.Controller, session.Player.Pawn, session.Player.PlayerState]));
        List<(string, Vector3D, string)> found = [];
        foreach (ActorContentBlock block in session.Sent.Where(bunch => bunch is { Channel: ChannelLayout.Controller, Opened: false, PackageExports: false } && IsForActor(bunch))
            .Select(bunch => ActorContentBlock.Read(new BitReader(bunch.Payload, bunch.PayloadBits))).Where(block => block is { HasRepLayout: false, PayloadBits: > 0 }))
        {
            if (calls.ReadFields(PlayerClasses.PlayerController.Class, block, RpcDirection.Client)[0].Field.Name != FunctionNames.LoadLevelInstanceBySoftObjectPtr)
            {
                continue;
            }

            Dictionary<string, object?> parameters = calls.ReadCall(PlayerClasses.PlayerController.Class, block, RpcDirection.Client).Parameters;
            Assert.Equal(default(Rotator), parameters[PropertyNames.Rotation]);
            found.Add(((string)parameters[PropertyNames.InLevel]!, (Vector3D)parameters[PropertyNames.InLocation]!, (string)parameters[PropertyNames.InName]!));
        }

        return found;
    }

    // Whether a bunch is for the channel's actor itself and not for a component or an item of it, which its second bit tells.
    private static bool IsForActor(ChannelBunch bunch)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        _ = reader.ReadBit();
        return reader.Remaining > 0 && reader.ReadBit();
    }

    // What a raider carries of what they started with, by name.
    private static IEnumerable<string> Carried(RaidPlayer player) => player.Inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>()
        .GroupBy(item => (Name: TestGameData.Data.Items.All.Single(known => known.UsableIndex == item.AssetIndex).TechnicalName, item.Durability, item.Quality))
        .Where(item => item.Key.Name is "DA_Item_Pistol_01" or "DA_Item_LightAmmo" or "DA_Item_HealingHoT_Small")
        .Select(item => FormattableString.Invariant($"{item.Key.Name} x{item.Sum(stack => stack.Amount)} {item.Key.Durability} q{item.Key.Quality}"))
        .Order(StringComparer.Ordinal);

    private static IReadOnlyDictionary<ulong, ObjectExport> Records(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records;

    private static string PathOf(IReadOnlyDictionary<ulong, ObjectExport> named, ulong guid)
    {
        StaticObjectExport record = Assert.IsType<StaticObjectExport>(named[guid]);
        return record.OuterGuid == 0 ? record.Path : $"{PathOf(named, record.OuterGuid)}/{record.Path}";
    }
}
