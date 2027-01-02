using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Content;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Host.Services.Social;
using Ares.Host.Services.Status;
using Ares.Host.Services.Telemetry;
using Ares.Host.Services.Voice;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Accounts;
using Ares.Structs.Backend.Bootstrap;
using Ares.Structs.Backend.Eos;
using Ares.Structs.Backend.Identity;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Backend.Social;
using Ares.Structs.Backend.Telemetry;
using Ares.Structs.Backend.Voice;

namespace Ares.Host.Services.Routing;

/// <summary>A backend route handler.</summary>
public delegate Task<ServiceReply> RouteHandler(BackendRequest request, CancellationToken cancellationToken);

/// <summary>One backend route.</summary>
/// <param name="Handler">Produces the reply.</param>
/// <param name="RequiresIdentity">
/// The caller must present a valid identity token of an unbanned account; the signed-in player is
/// resolved only for these routes. Only the game's sign-in and ARES's own endpoints are open; the game
/// calls nothing else before it.
/// </param>
/// <param name="Delay">Wait before replying. Some bootstrap replies arriving too early made client startup fail intermittently.</param>
public sealed record BackendRoute(RouteHandler Handler, bool RequiresIdentity = true, TimeSpan Delay = default);

/// <summary>
/// Every route Host serves, matched exactly on method and path but for those below the quests' and the compensations' paths: the game's
/// backend API and ARES's own endpoints. Anything else is HTTP 501.
/// </summary>
public sealed partial class BackendRoutes
{
    /// <summary>Path of the liveness check, answered for any method.</summary>
    private const string HealthPath = "/health";

    private const string Get = "GET";
    private const string Post = "POST";
    private const string Patch = "PATCH";
    private const string AnyMethod = "*";

    private readonly Dictionary<string, BackendRoute> _routes = new(StringComparer.Ordinal);

    /// <summary>Registers all routes against the services.</summary>
    public BackendRoutes(HostSettings settings, IdentityService identity, PlayerRegistry players, SocialService social, SignInService signIn,
        LauncherTokens launcherTokens, RaidScenarios scenarios, JsonEventLog log, TimeProvider time, VoiceServer? voice = null,
        RegistrationService? registration = null, Func<CancellationToken, Task<bool>>? mongoPing = null)
    {
        // ARES endpoints.
        Open(Get, PublicStatus.Path, (_, _) => Task.FromResult(ServiceReply.Ok(PublicStatus.Current(settings, players))));
        if (mongoPing is not null)
        {
            Open(Get, ReadinessStatus.Path, async (_, token) =>
            {
                ReadinessStatus readiness = await ReadinessStatus.EvaluateAsync(
                    mongoPing, players.HasAllocator, settings.Registration, cancellationToken: token).ConfigureAwait(false);
                return new ServiceReply(readiness.Ready ? 200 : 503, readiness);
            });
        }
        Open(Get, ArchiveKeysEndpoint.Path, (_, _) => Task.FromResult(ServiceReply.Ok(settings.ArchiveKeys.ToDocument(settings.GameBuild))));
        Open(Post, SignInService.StartPath, (request, _) => Task.FromResult(signIn.Start(request.Read<SignInStartRequest>())));
        Open(Post, SignInService.FinishPath, (request, _) => Task.FromResult(signIn.Finish(request.Read<SignInFinishRequest>())));
        if (registration is not null)
        {
            Open(Post, RegistrationService.Path, (request, _) => Task.FromResult(registration.Register(request.Read<RegisterRequest>(), request.ClientAddress)));
        }
        Launcher(Get, SocialService.LauncherFriendsPath, launcherTokens, (_, account) => ServiceReply.Ok(social.LauncherFriends(account)));
        Launcher(Post, SocialService.LauncherRequestPath, launcherTokens, (request, account) => social.LauncherRequest(account, request.Read<LauncherFriendRequest>()));
        Launcher(Post, SocialService.LauncherRemovePath, launcherTokens, (request, account) => social.LauncherRemove(account, request.Read<LauncherFriendRequest>()));
        Open(AnyMethod, HealthPath, (_, _) => Task.FromResult(ServiceReply.Ok(new JsonObject { ["service"] = "ARES-Host" })));
        Open(AnyMethod, UiTelemetry.TransferBatchedPath, (request, _) =>
        {
            LogUiTelemetry(request, log, time);
            return Task.FromResult(ServiceReply.Ok(new RawReply(GrpcWeb.ContentType, GrpcWeb.EmptyOkResponse())));
        });

        // Identity and bootstrap. Prelude comes before sign-in and the device lookup may carry no Host token; both get an empty object.
        Open(Post, IdentityPaths.Prelude, (_, _) => Task.FromResult(ServiceReply.Ok(EmptyResponse.Instance)));
        Open(Post, PlatformPaths.AnticheatLookupDeviceId, (_, _) => Task.FromResult(ServiceReply.Ok(EmptyResponse.Instance)));
        Open(Post, IdentityPaths.Token, (request, _) =>
        {
            (OAuthTokenResponse? signedIn, Account? account, bool gameStarted) = identity.SignIn(request);
            if (gameStarted)
            {
                players.GameStarted(account!.UserId);
            }

            log.Write("game_sign_in", new JsonObject
            {
                ["name"] = account?.Name,
                ["user"] = account?.UserId,
                ["grant"] = request.FormValue(OAuthTokenForm.GrantType),
                ["result"] = signedIn is null ? "rejected" : "signed_in",
            });
            return Task.FromResult(signedIn is null ? ServiceReply.Error(401, "invalid_launch_key") : ServiceReply.Ok(signedIn));
        });
        Player(Get, ProfilePaths.Profile, (_, player) => player.Profiles.Create());
        Player(Get, ProfilePaths.Raiders, (_, player) => IdentityService.Raiders(player.Account.UserId));
        Player(Post, IdentityPaths.PlatformProfiles, (request, player) =>
            IdentityService.PlatformProfiles(player.Profiles.Create(), request.Read<PlatformProfilesRequest>()).Response);
        Player(Get, IdentityPaths.ThirdPartyAccessToken, (_, player) => identity.ThirdPartyAccessToken(player.Account));
        Player(Post, BootstrapPaths.Manifest, (request, player) =>
            identity.Manifest(request.Read<ManifestRequest>(), player.Inventory.DefinitionHash(time.GetUtcNow()), player.Settings.HasFirstStart));
        Add(Post, BootstrapPaths.LatestBuild, request => IdentityService.LatestBuild(request.Read<LatestBuildRequest>()));
        Add(Get, EosEndpoints.DefaultSdkConfigurationPath, EosSdkConfigurationDefaults.Configuration);
        Add(Get, EosEndpoints.GameProductSdkConfigurationPath, EosSdkConfigurationDefaults.Configuration);
        Add(Post, EosEndpoints.TokenPath, request => identity.EosToken(
            new EosTokenRequest(request.FormValue("grant_type"), request.FormValue("deployment_id"), request.FormValue("nonce")),
            request.Authorization).Response);

        // Accounts.
        Player(Post, AccountPaths.GetPersistentPlayerKeys, async (_, player, token) =>
        {
            await player.Matchmaking.SettleOnboardingRaidAsync(token).ConfigureAwait(false);
            return ServiceReply.Ok(new PersistentPlayerKeysResponse(player.Settings.GetKeys()));
        });
        Player(Post, AccountPaths.SetPersistentPlayerKeys, (request, player, _) =>
        {
            (IReadOnlyList<PersistentPlayerKey>? updated, string? error) = player.Settings.SetKeys(request.Read<SetPersistentPlayerKeysRequest>().PersistentPlayerKeys);
            return Task.FromResult(updated is null ? ServiceReply.Error(400, error!) : ServiceReply.Ok(new PersistentPlayerKeysResponse(updated)));
        });

        // Party and notifications.
        Player(Post, SocialPaths.CreateParty, (request, player, _) => player.Party.CreateAsync(request.Read<CreatePartyRequest>()));
        Player(Patch, SocialPaths.UpdatePartyAttributes, (request, player, _) => player.Party.UpdateAttributesAsync(request.Read<UpdatePartyAttributesRequest>()));
        Player(Post, SocialPaths.UpdatePartyMemberData, (request, player, _) => player.Party.UpdateMemberAsync(request.Read<UpdatePartyMemberDataRequest>()));
        Player(Post, SocialPaths.SetReadyForMatchmaking, (request, player, _) => player.Party.SetReadyAsync(request.Read<SetReadyForMatchmakingRequest>()));
        Player(Get, SocialPaths.GetParty, (_, player, _) => player.Party.GetAsync());
        Player(Post, SocialPaths.InviteToParty, (request, player, _) => player.Party.InviteAsync(request.Read<InviteToPartyRequest>(), social));
        Player(Post, SocialPaths.JoinParty, (request, player, _) => player.Party.JoinAsync(request.Read<JoinPartyRequest>()));
        Player(Post, SocialPaths.KickFromParty, (request, player, _) => player.Party.KickAsync(request.Read<KickFromPartyRequest>()));
        Player(Post, SocialPaths.LeaveParty, (_, player, _) => player.Party.LeaveAsync());
        Player(Post, SocialPaths.UpdatePartyData, (request, player, _) => player.Party.UpdatePartyDataAsync(request.Read<UpdatePartyDataRequest>()));
        Player(Post, ProgressionPaths.PartyInventory, (_, player, _) => player.Party.PublishInventoryChangedAsync());
        Player(Post, ProgressionPaths.ListInventories, (request, player) =>
            players.PartyInventories(player.Account.UserId, request.Read<ListInventoriesRequest>().EmbarkUserIds ?? []));
        Player(Post, SocialPaths.Notifications, (request, player, token) => player.Notifications.PollAsync(request.Read<NotificationsRequest>(), token));
        Player(Post, PlatformPaths.Heartbeat, (_, player) =>
        {
            player.Notifications.Heartbeat();
            return EmptyResponse.Instance;
        });

        // Friends and presence.
        Player(Get, SocialPaths.Friends, (_, player) => social.Friends(player.Account.UserId));
        Player(Get, SocialPaths.RecentlyPlayedWith, (_, player) => social.RecentlyPlayedWith(player.Account.UserId));
        Player(Post, SocialPaths.SetRichPresence, (request, player) => social.SetPresence(player.Account, request.Read<SetRichPresenceRequest>()));
        Player(Post, SocialPaths.GetRichPresence, (request, _) => social.GetPresence(request.Read<GetRichPresenceRequest>()));
        Add(Post, SocialPaths.PresenceAllowlist, EmptyResponse.Instance);
        Player(Post, SocialPaths.RequestFriendship, (request, player, _) =>
            Task.FromResult(social.RequestFriendship(player.Account, request.Read<RequestFriendshipRequest>())));
        Player(Post, SocialPaths.RequestFriendshipByDisplayName, (request, player, _) =>
            Task.FromResult(social.RequestFriendshipByDisplayName(player.Account, request.Read<RequestFriendshipByDisplayNameRequest>())));
        Player(Post, SocialPaths.DeleteFriendship, (request, player, _) =>
            Task.FromResult(social.DeleteFriendship(player.Account, request.Read<DeleteFriendshipRequest>())));
        Player(Post, ProfilePaths.ByDisplayName, (request, _, _) => Task.FromResult(social.ProfileByDisplayName(request.Read<ProfileByDisplayNameRequest>())));
        Player(Get, SocialPaths.BlockedPlayers, (_, player) => social.BlockedPlayers(player.Account.UserId));
        Player(Post, SocialPaths.BlockPlayer, (request, player, _) => Task.FromResult(social.Block(player.Account, request.Read<BlockPlayerRequest>())));
        Player(Post, SocialPaths.UnblockPlayer, (request, player, _) => Task.FromResult(social.Unblock(player.Account, request.Read<BlockPlayerRequest>())));

        // Voice chat.
        if (voice is not null)
        {
            Player(Post, VoicePaths.Credentials, (request, player) =>
                VoiceCredentials.Issue(voice.ClientUrl, voice.Tickets, player.Account.UserId, player.Party.Roster?.PartyId,
                    request.Read<VoiceChatCredentialsRequest>(), log));
        }

        // Matchmaking.
        Add(Post, MatchmakingPaths.Scenarios, _ => scenarios.At(time.GetUtcNow()));
        Player(Post, MatchmakingPaths.MatchStart, (request, player, token) => player.Matchmaking.StartAsync(request.Read<MatchStartRequest>(), token));
        Player(Post, MatchmakingPaths.MatchStatus, (request, player, token) => player.Matchmaking.StatusAsync(request.Read<TicketRequest>(), token));
        Player(Post, MatchmakingPaths.MatchCancel, (request, player, token) => player.Matchmaking.CancelAsync(request.Read<TicketRequest>(), token));
        Player(Post, MatchmakingPaths.ConfirmPartyMatch, (request, player, token) => player.Matchmaking.ConfirmAsync(request.Read<TicketRequest>(), token));
        Player(Post, MatchmakingPaths.SquadLayout, (request, player, token) => player.Matchmaking.SquadLayoutAsync(request.Read<TicketRequest>(), token));
        Player(Post, MatchmakingPaths.GameServerStatus, (request, player, token) => player.Matchmaking.GameServerAsync(request.Read<GameServerStatusRequest>(), token));
        Player(Post, MatchmakingPaths.PlayerActivity, async (_, player, token) => ServiceReply.Ok(await player.Matchmaking.ActivityAsync(token).ConfigureAwait(false)));

        // Progression: the player's inventory, offers and levels, and the empty state of a fresh account for the rest.
        Player(Get, ProgressionPaths.GameData, (_, player) => player.Inventory.GameData(time.GetUtcNow()));
        Player(Get, ProgressionPaths.Ftue, (_, player) => new FtueResponse(player.Settings.GetKeys().Any(key =>
            key.Key == PersistentPlayerKeyNames.FirstStartupExtracted && string.Equals(key.Value, "true", StringComparison.OrdinalIgnoreCase))));
        Add(Get, ProgressionPaths.PcCafeList, _ => new PcCafeEventResponse([], [], new PcCafeAttendance(0, []),
            new PcCafeMission(0, []), time.GetUtcNow().ToUnixTimeSeconds(), StartAt: 0, EndAt: 0));
        AddQuests(log, time);
        Player(Get, ProgressionPaths.Inventory, async (_, player, token) => ServiceReply.Ok(await player.Matchmaking.InventoryAsync(time.GetUtcNow(), token).ConfigureAwait(false)));
        Player(Post, ProgressionPaths.BatchOperation, async (request, player, token) =>
        {
            LogUndecodedOperations(request, log);
            InventoryOperationsRequest operations = request.Read<InventoryOperationsRequest>();
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory => inventory.Commit(operations, time.GetUtcNow()), token).ConfigureAwait(false);
            LogRefusedOperations(request, reply, log);
            return reply;
        });
        Player(Post, ProgressionPaths.UpgradeInventoryItem, async (request, player, token) =>
        {
            UpgradeInventoryItemRequest upgrade = request.Read<UpgradeInventoryItemRequest>();
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory =>
                InventoryStore.UpgradeReply(inventory.Commit(InventoryStore.UpgradeOperations(upgrade), time.GetUtcNow()), upgrade.InstanceId ?? ""), token).ConfigureAwait(false);
            LogRefusedUpgrade(upgrade, player.Inventory, reply, log);
            return reply;
        });
        Player(Post, ProgressionPaths.AcceptOffer, async (request, player, token) =>
        {
            AcceptOfferRequest offer = request.Read<AcceptOfferRequest>();
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory =>
                inventory.Commit(inventory.OfferOperations(offer), time.GetUtcNow()), token).ConfigureAwait(false);
            LogRefusedOffer(offer.OfferId, reply, log);
            return reply;
        });
        Player(Post, ProgressionPaths.AcceptBuildOffer, async (request, player, token) =>
        {
            AcceptBuildOfferRequest build = request.Read<AcceptBuildOfferRequest>();
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory =>
                inventory.BuildReply(inventory.Commit(inventory.BuildOperations(build), time.GetUtcNow()), build.OfferId), token).ConfigureAwait(false);
            LogRefusedOffer(build.OfferId, reply, log);
            return reply;
        });
        Player(Get, ProgressionPaths.TimedOfferTransactions, async (_, player, token) =>
            ServiceReply.Ok(await player.Matchmaking.TimedOfferTransactionsAsync(time.GetUtcNow(), token).ConfigureAwait(false)));
        Player(Post, ProgressionPaths.ClaimRoundCraftingOffers, (request, player, token) =>
            player.Matchmaking.ChangeInventoryAsync(request.Key, inventory => inventory.CollectScrappy(time.GetUtcNow()), token));
        Player(Post, ProgressionPaths.UpgradeSkill, async (request, player, token) =>
        {
            UpgradeSkillRequest upgrade = request.Read<UpgradeSkillRequest>();
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory => inventory.UpgradeSkill(upgrade.NodeId), token).ConfigureAwait(false);
            LogRefusedSkillChange("upgrade", upgrade.NodeId, reply, log);
            return reply;
        });
        Player(Post, ProgressionPaths.RefundSkills, async (request, player, token) =>
        {
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory => inventory.RefundSkills(time.GetUtcNow()), token).ConfigureAwait(false);
            LogRefusedSkillChange("refund", null, reply, log);
            return reply;
        });
        Player(Get, ProgressionPaths.CodexEntries, async (_, player, token) => ServiceReply.Ok((await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false)).CodexEntries()));

        // Every number the player has, whatever scopes the request names, and every raid that is kept, in one page.
        Player(Post, ProgressionPaths.PlayerStats, async (_, player, token) => ServiceReply.Ok((await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false)).PlayerStats()));
        Player(Get, ProgressionPaths.RoundStats, async (_, player, token) =>
            ServiceReply.Ok((await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false)).RoundStats(time.GetUtcNow())));
        AddProjects(log, time);
        AddExpeditions(log, time);

        // The Trials. A raid's result gives points, so it is settled first.
        Trials(Get, ProgressionPaths.MasteryObjectives, (inventory, _) => inventory.Trials(time.GetUtcNow()));
        Trials(Get, ProgressionPaths.League, (inventory, _) => inventory.League(time.GetUtcNow()));
        Trials(Get, ProgressionPaths.LeagueProfiles, (inventory, _) => inventory.LeagueProfiles(time.GetUtcNow()));
        Trials(Get, ProgressionPaths.SeasonalRewards, (inventory, _) => inventory.SeasonalRewards(time.GetUtcNow()));
        Trials(Post, ProgressionPaths.Ranks, (inventory, request) => inventory.Ranks(request.Read<RanksRequest>(), time.GetUtcNow()));
        Player(Get, ProgressionPaths.Levels, (_, player) => new LevelsResponse(player.Inventory.Levels));
        Add(Post, ProgressionPaths.ReconcileStore, new StoreReconcileResponse(Changeset.Empty, []), TimeSpan.FromSeconds(2));
        Player(Post, ProgressionPaths.GameDataStore, (_, player) => player.Inventory.Catalog.StoreBook.Response ?? (object)EmptyResponse.Instance);
        Player(Post, ProgressionPaths.PurchaseProducts, async (request, player, token) =>
        {
            PurchaseProductsRequest wanted = request.Read<PurchaseProductsRequest>();
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory => inventory.BuyProducts(wanted, time.GetUtcNow()), token).ConfigureAwait(false);
            if (reply.Body is ErrorResponse error)
            {
                log.Write(new JsonObject { ["refused_purchase"] = string.Join(", ", wanted.ProductIds ?? []), ["error"] = error.Error });
            }

            return reply;
        });
        // The points of a raid's feats go into the pass with the first of these, and their rewards come with the second, which the menu shows them from.
        Player(Get, ProgressionPaths.BattlePasses, async (_, player, token) =>
            ServiceReply.Ok((await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false)).RewardPasses(time.GetUtcNow())));
        Player(Post, ProgressionPaths.ReconcileBattlePass, async (request, player, token) =>
        {
            InventoryStore inventory = await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false);
            return inventory.Once(request.Key, () => ServiceReply.Ok(inventory.FillRewardPass(time.GetUtcNow())));
        }, TimeSpan.FromSeconds(2));
        Player(Post, ProgressionPaths.AutoClaimBattlePass, async (request, player, token) =>
        {
            InventoryStore inventory = await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false);
            return inventory.Once(request.Key, () => ServiceReply.Ok(inventory.ClaimRewardPass(time.GetUtcNow())));
        }, TimeSpan.FromSeconds(2));
        Player(Post, ProgressionPaths.SetActiveBattlePass, async (request, player, token) =>
        {
            SetActiveBattlePassRequest chosen = request.Read<SetActiveBattlePassRequest>();
            InventoryStore inventory = await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false);
            return inventory.Once(request.Key, () => inventory.ChooseRewardPass(chosen.BattlePassId, time.GetUtcNow()));
        });
        Player(Post, ProgressionPaths.AutoClaimLevels, (_, player) => new AutoClaimLevelsResponse(Changeset.Empty, player.Inventory.Levels), TimeSpan.FromSeconds(2));

        // Platform services.
        Add(Get, PlatformPaths.AnticheatConfig, BackendContent.AnticheatConfig);
        Add(Get, PlatformPaths.AnybrainEligibility, new AnybrainEligibilityResponse(Eligible: false, IsEligible: false));
        Add(Post, PlatformPaths.AnticheatRestrictions, new RestrictionsResponse([]));
        Add(Get, PlatformPaths.IsRestricted, new RestrictionsResponse([]));
        Add(Get, PlatformPaths.VideoEncryptionKeys, new VideoEncryptionKeysResponse(new UnknownVideoEncryptionKeys()));
        Player(Get, PlatformPaths.GameSettings, (_, player) => player.Inventory.Catalog.GameSettings);
        Player(Post, PlatformPaths.Localizations, (request, player) =>
            new LocalizationResponse([.. player.Inventory.Catalog.Localization(request.Read<LocalizationRequest>().Locale).Entries, .. player.Inventory.MessageTexts()]));
        AddMail(log, time);

        // Accepted with an empty object; their reply formats are not decoded yet.
        foreach ((string method, string path) in s_emptyReplies)
        {
            Add(method, path, EmptyResponse.Instance);
        }
    }

    /// <summary>
    /// The route for <paramref name="method"/> and <paramref name="path"/>, or one registered for any
    /// method on that path, or null. Every path below the quests' and the Expeditions' has one, and what is sent to any below the compensations'
    /// claims them.
    /// </summary>
    public BackendRoute? Find(string method, string path)
    {
        return _routes.GetValueOrDefault(Key(method, path)) ?? _routes.GetValueOrDefault(Key(AnyMethod, path))
            ?? (path.StartsWith(OtherQuestPaths, StringComparison.Ordinal) ? _otherQuests
                : path.StartsWith(ProgressionPaths.OtherExpeditions, StringComparison.Ordinal) ? _otherExpeditions : null)
            ?? (method == Post && path.StartsWith(OtherCompensationPaths, StringComparison.Ordinal) ? _routes[Key(Post, ProgressionPaths.ClaimCompensations)] : null);
    }

    private static readonly (string Method, string Path)[] s_emptyReplies =
    [
        (Post, PlatformPaths.UnknownUpdate),
        (Post, PlatformPaths.UnknownNotify),
        (Post, IdentityPaths.TenancyUserSync),
        (Get, PlatformPaths.Proxy),
        (Get, PlatformPaths.Quilkin),
        (Get, ProgressionPaths.CommunityEvent),
        (Post, PlatformPaths.Announcements),
        (Get, ProgressionPaths.MicrosoftStoreAccessToken),
        (Post, PlatformPaths.DistributionPlatformAchievements),
        (Post, PlatformPaths.Tweakables),
    ];

    /// <summary>Logs each UI event of a telemetry batch.</summary>
    private static void LogUiTelemetry(BackendRequest request, JsonEventLog log, TimeProvider time)
    {
        foreach (JsonObject item in UiTelemetryLog.Project(request.Body))
        {
            log.Write(new JsonObject { ["time"] = time.GetUtcNow().ToUnixTimeMilliseconds() / 1000.0, ["client_ui_event"] = item });
        }
    }

    /// <summary>
    /// Logs, as received, each batch operation Host cannot decode. Batch operations hold only item and
    /// offer ids.
    /// </summary>
    private static void LogUndecodedOperations(BackendRequest request, JsonEventLog log)
    {
        if (request.Json is not { } body || !body.TryGetProperty("operations", out JsonElement operations) || operations.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (JsonElement operation in operations.EnumerateArray())
        {
            InventoryOperation? decoded;
            try
            {
                decoded = operation.Deserialize<InventoryOperation>(BackendJson.Options);
            }
            catch (Exception error) when (error is JsonException or NotSupportedException)
            {
                decoded = null;
            }

            if (decoded is null)
            {
                log.Write(new JsonObject { ["undecoded_batch_operation"] = JsonNode.Parse(operation.GetRawText()) });
            }
        }
    }

    /// <summary>
    /// Logs, as received, the operations of a batch Host refused as malformed or invalid, with the error code, so a batch
    /// Host does not handle yet can be read back. Batch operations hold only item and offer ids.
    /// </summary>
    private static void LogRefusedOperations(BackendRequest request, ServiceReply reply, JsonEventLog log)
    {
        if (reply is { StatusCode: 400, Body: ErrorResponse error } && request.Json is { } body && body.TryGetProperty("operations", out JsonElement operations))
        {
            log.Write(new JsonObject { ["refused_batch_operations"] = JsonNode.Parse(operations.GetRawText()), ["error"] = error.Error });
        }
    }

    /// <summary>Logs an offer a direct offer call could not buy, with the reason.</summary>
    private static void LogRefusedOffer(long offerId, ServiceReply reply, JsonEventLog log)
    {
        if (reply.Body is ErrorResponse error)
        {
            log.Write(new JsonObject { ["refused_offer"] = offerId, ["error"] = error.Error });
        }
    }

    /// <summary>
    /// Logs a direct upgrade call Host refused, with the item it names and the reason. The game shows its upgrade screen
    /// before Host answers and says nothing about a refusal, so only the log tells that nothing was upgraded.
    /// </summary>
    private static void LogRefusedUpgrade(UpgradeInventoryItemRequest upgrade, InventoryStore inventory, ServiceReply reply, JsonEventLog log)
    {
        if (reply.Body is ErrorResponse error)
        {
            log.Write(new JsonObject
            {
                ["refused_upgrade"] = inventory.Snapshot.Items.FirstOrDefault(item => item.InstanceId == upgrade.InstanceId)?.GameAssetId,
                ["target"] = upgrade.TargetItemGameAssetId,
                ["error"] = error.Error,
            });
        }
    }

    /// <summary>Logs a skill tree change a player could not make, with the node it names, if any, and the reason.</summary>
    private static void LogRefusedSkillChange(string change, long? nodeId, ServiceReply reply, JsonEventLog log)
    {
        if (reply.Body is ErrorResponse error)
        {
            log.Write(new JsonObject { ["refused_skill_change"] = change, ["node"] = nodeId, ["error"] = error.Error });
        }
    }

    private static string Key(string method, string path)
    {
        return method + " " + path;
    }

    private void Register(string method, string path, BackendRoute route)
    {
        _routes.Add(Key(method, path), route);
    }

    private void Open(string method, string path, RouteHandler handler)
    {
        Register(method, path, new BackendRoute(handler, RequiresIdentity: false));
    }

    // A launcher endpoint: open to the dispatcher, which knows only game identity tokens, and checked here against
    // launcher tokens instead. It never loads the player or marks them online.
    private void Launcher(string method, string path, LauncherTokens tokens, Func<BackendRequest, Account, ServiceReply> handler)
    {
        Open(method, path, (request, _) => Task.FromResult(tokens.Authenticate(request.Authorization) is { } account
            ? handler(request, account)
            : ServiceReply.Error(401, "launcher_sign_in_required")));
    }

    // An answer about the player's Trials, or an empty object when there is none.
    private void Trials(string method, string path, Func<InventoryStore, BackendRequest, object?> reply) => Player(method, path, async (request, player, token) =>
        ServiceReply.Ok(reply(await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false), request) ?? EmptyResponse.Instance));

    private void Add(string method, string path, object reply, TimeSpan delay = default)
    {
        Register(method, path, new BackendRoute((_, _) => Task.FromResult(ServiceReply.Ok(reply)), Delay: delay));
    }

    private void Add(string method, string path, Func<BackendRequest, object> reply)
    {
        Register(method, path, new BackendRoute((request, _) => Task.FromResult(ServiceReply.Ok(reply(request)))));
    }

    private void Player(string method, string path, Func<BackendRequest, PlayerServices, object> reply, TimeSpan delay = default)
    {
        Player(method, path, (request, player, _) => Task.FromResult(ServiceReply.Ok(reply(request, player))), delay);
    }

    private void Player(string method, string path, Func<BackendRequest, PlayerServices, CancellationToken, Task<ServiceReply>> handler, TimeSpan delay = default)
    {
        Register(method, path, new BackendRoute((request, token) => handler(request, request.Player!, token), Delay: delay));
    }
}
