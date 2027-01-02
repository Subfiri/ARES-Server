using System.Collections.Frozen;

namespace Ares.Host.Services.SharedLogs;

/// <summary>What a field of a log event holds, which decides how a shared log shows it.</summary>
internal enum SharedLogField
{
    /// <summary>A text ARES wrote itself, or a number: shown, but for the ids, names and addresses in it.</summary>
    Text,

    /// <summary>A text that may hold what somebody typed or sent: only the words ARES knows are shown.</summary>
    Words,

    /// <summary>An account's name.</summary>
    Name,

    /// <summary>A player: an id, a name, or the number or handle that stands for one in a raid.</summary>
    Person,

    /// <summary>A host, with or without its port; a number is a port.</summary>
    Address,

    /// <summary>A folder or file on the server.</summary>
    Folder,

    /// <summary>Why a raid refused a packet, which ends with places in ARES's code.</summary>
    Refusal,

    /// <summary>A version, of ARES or as a client sent it, or the commit of one.</summary>
    Version,

    /// <summary>An exception with its stack trace.</summary>
    Trace,

    /// <summary>An object whose member names are the game's or ARES's: a class, a call, a packet.</summary>
    Members,

    /// <summary>An object whose member names a client chose.</summary>
    SentMembers,

    /// <summary>Never shown.</summary>
    Hidden,
}

/// <summary>
/// Every field of ARES's log events, of this version and of older ones, by its name wherever it stands. A field that is not
/// listed is left out of a shared log: add a new one here, under what it holds.
/// </summary>
internal static class SharedLogFields
{
    private const string Text = """
        account_register action addresses admin air alive allocated_mb angle_deg arc arc_channels arc_damage arc_failures arc_frames arcs arcs_ready area area_loot_values
        arrival_collision assigned_ssrc attempts audio_level audio_levels audio_ssrc average average_ms awareness backlog beacon_debris beacon_drops
        beacon_panels bird_flocks blackboard_frames breach_requests bridges bullet_hits bunker buried_loot buttons bytes cancelled_breaches cancelled_descents cause
        class classes clearness client_ui_event clock collisions completed_descents connections containers content_changes content_layer count crashed_arcs crowded_out csrc_count cursor deaths
        decided_by_rule declared_bytes delivered delivery departure descents distance_m door_breaches door_presses door_unlocks doors_held_open dtls_role
        dtls_started elevator_calls elevator_changes elevator_departures elevator_descents elevator_requests elevator_states elevators_ready
        emote_activations engaged error_code error_view experience explore extension_profile extraction_calls extraction_departures
        extraction_point_changes extraction_point_states extraction_points_ready extraction_requests extractor_version file fill_seconds finds
        expedition expedition_worth expeditions_departed quests_reset
        fingerprint_matches first_byte flash_freezes food forced free_standing frigate_containers frigate_cores frigate_weak_points from from_target game_build game_data game_sign_in
        gc gen0 gen1 gen2 grab_removals grounded harvester_core harvester_lockers hatch_exits hatch_states hatch_unlocks hatches_ready header_bytes height
        height_fields held_back hidden_fields hidden_line hidden_lines high hits hook hook_throws http_error husks ice_walls identity_tokens ignored_door_requests input
        input_ahead_of_clock input_decode_error input_decode_failures input_equip_change input_equip_target input_frame input_position
        input_weapon_flags input_yaw_degrees interrupted interrupted_grab_removals interrupted_knockouts inventory_moves inventory_reservation issued
        items items_dropped kind knockouts ladders_in_progress ladders_ready landed_extractors landed_probes largest_oversized_bits largest_oversized_channel
        largest_split_bits largest_split_channel largest_split_unreliable_bits largest_split_unreliable_channel launcher_friends launcher_sign_in level
        lifts lighting lines load_ms local_matchmaking local_notification_created local_notification_delivery location
        loop_ms loose loot_channel_opens loot_channels loot_failed loot_failures loot_ready loot_requests loot_value loot_waiting low map map_collision
        map_condition map_conditions_without_map maps matchmaking max max_attempts max_channel max_ms max_players max_send_wait_ms medium members
        milliseconds missing_door_keys missing_hatch_keys missing_items missing_settings modal mode moves_over_limit moving_ground navigation network_clients
        network_version next node notified observed off offer offers offline oldest_pending_ms onboarding onboarding_raid_port onboarding_raids outcome overruled_plugin oversized parent_area parts_destroyed patched_methods payload_bytes
        payload_type phase pickup_channels pickup_requests pickups_ready pickups_taken pid placed placements planned player_data player_phase plugin plugin_check plugin_settings plugins
        plugins_off plugins_with_code
        position_jump position_jumps position_reseed_detail position_reseed_kinds position_reseed_last position_reseed_worst position_reseeds
        power_circuits power_generators previous_navigation probe_states probe_use probes_ready problem purpose quest_goals quest_objects quick_item_frame_holds
        quick_item_last_hold quick_item_requests raid_appearance raid_arc_alertness raid_arc_back_out raid_arc_barrage raid_arc_breached raid_arc_call raid_arc_damage raid_arc_died
        raid_arc_ferry raid_arc_ground_fire raid_arc_hazard raid_arc_inside raid_arc_jump raid_arc_laser raid_arc_leap raid_arc_mines raid_arc_missile raid_arc_network_alert raid_arc_part_destroyed raid_arc_ram raid_arc_shield
        raid_arc_shockwave raid_arc_shot raid_arc_shotgun raid_arc_shrapnel raid_arc_spawned raid_arc_staggered raid_arc_stomp raid_arc_strike raid_arc_takeoff raid_arc_throw_off raid_arc_thump raid_arc_wreck_opened raid_arc_wreck_press_rejected raid_bullet_hit raid_capacity raid_carry raid_clock_pause raid_event raid_landing raid_launcher_round raid_level_copies raid_loot
        raid_loot_open raid_photo raid_pickup raid_player_damage raid_player_heal raid_player_life raid_players raid_results_unsettled raid_server raid_sky_lights
        raid_slot raid_thrown_missile raid_weather receive refused_downed_interactions refused_interaction_requests refused_project_change refused_purchase refused_quest_change refused_skill_change refused_upgrade
        rejected_emote_calls rejected_inventory_log rejected_inventory_requests reload_log reloads_completed reported_speed requested roof_raider round
        rtcp_received rtp_forwarded rtp_received rtp_rejected run runs scavenge scenario scrappy seed sequence service session_state shots shots_fired
        shoulder_swap_requests sideways simulated_airborne simulated_flashlight simulated_locomotion simulated_missing_frames simulated_shoulder_swap
        simulated_speed simulated_stance skipped_by_group_cap skipped_by_limiter skipped_by_roll skipped_class_disabled skipped_class_unsupported
        skipped_facing_prop skipped_group_not_picked skipped_inactive_layer skipped_no_container_type skipped_no_place skipped_nothing_to_hold
        skipped_unsupported_class slope slope_degrees slot slow social_block social_friendship socket_error sockets source spawned spawned_by_loot_value spawners speed split
        split_unreliable ssrc stacks_lost started stash_items stash_slots state state_machine station_offer_path stations status stuck_seconds supply_depots target time times to total tower_boxes transport undecoded
        unexpected_error unknown_interaction_requests unlock_requests unlocks unresolved untiered voice_bad_message voice_credentials
        voice_first_rtp voice_join voice_join_rejected voice_leave voice_media voice_media_error voice_server voice_session voice_stray_datagram
        voice_unknown_message world would_hit yaw_degrees zipline_attaches zipline_launchers ziplines_ready
        """;

    private const string Words = """
        admin_command arguments auth_scheme body_keys client_close console_error content_type database_error error event game_server grant host_admin
        local_matchmaking_cancel_error local_party message method party party_max_size path proximity query_keys raid raid_admin raid_error reason
        quest received refused_compensation refused_offer repeated_request request_id response result retry_attempt rich_presence room shared_log_failed squad type unimplemented_local_route
        expedition_departure unknown_expedition_request unknown_level unknown_quest_request warning
        """;

    private static readonly FrozenDictionary<string, SharedLogField> s_fields = new (SharedLogField Field, string Names)[]
    {
        (SharedLogField.Text, Text),
        (SharedLogField.Words, Words),
        (SharedLogField.Name, "name other"),
        (SharedLogField.Person, "account addressee by ignored_member_attributes invited joined kicked left left_offline player players refused_departure social_presence ticket_user user user_id users"),
        (SharedLogField.Address, "admin_api advertised allocation_api bind endpoint game_port host ice listening media public_origin remote sign_in_address signalling"),
        (SharedLogField.Folder, "configuration_file content directory shared_log"),
        (SharedLogField.Refusal, "detail"),
        (SharedLogField.Version, "commit version"),
        (SharedLogField.Trace, "exception"),
        (SharedLogField.Members, "not_sent placeholder_classes raid_traffic sections_ms unhandled_calls unreliable_not_sent"),
        (SharedLogField.SentMembers, "body_types nested_keys string_lengths"),
        (SharedLogField.Hidden, "expedition_request_body extension_hex mongodb_database plugin_exception plugin_message project_request_body quest_request_body raid_bullet_call_hex refused_batch_operations undecoded_batch_operation undecoded_pings"),
    }.SelectMany(group => group.Names.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries), (group, name) => KeyValuePair.Create(name, group.Field)).ToFrozenDictionary();

    /// <summary>The names of all fields.</summary>
    internal static IEnumerable<string> All => s_fields.Keys;

    /// <summary>What the field <paramref name="name"/> holds, or null for one ARES does not know.</summary>
    internal static SharedLogField? Of(string name) => s_fields.TryGetValue(name, out SharedLogField field) ? field : null;
}
