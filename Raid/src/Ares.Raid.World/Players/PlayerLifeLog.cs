using System.Globalization;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>
/// The raid's players' life steps, one log line each: going down, revives, the give-up and surrender requests, the death,
/// the client being shown it, each step of the death exit's end of round, a frame of the character that has to wait, a
/// roll out of a state they were stuck in and the connection closing. Each line carries the raid's world time and the wall-clock time in UTC, and the steps after the
/// player's death the milliseconds since it. Written on the game loop only.
/// </summary>
public sealed class PlayerLifeLog
{
    /// <summary>Name of the log line of each step.</summary>
    public const string EventName = "raid_player_life";

    /// <summary>The downed player held the give-up prompt.</summary>
    public const string GiveUpReceived = "give_up_received";

    /// <summary>The player surrendered from the game's menu.</summary>
    public const string SurrenderReceived = "surrender_received";

    /// <summary>The character went down, with what downed it.</summary>
    public const string Downed = "downed";

    /// <summary>Step: a fall downed the character; its landing plays out before the downed node.</summary>
    public const string FatalLanding = "fatal_landing";

    /// <summary>The downed character was revived.</summary>
    private const string Revived = "revived";

    /// <summary>The character died, with what killed it.</summary>
    public const string Killed = "killed";

    /// <summary>The player's client was sent the character's death.</summary>
    public const string DeathShown = "death_shown";

    /// <summary>The controller's end-of-round component was sent; the death exit waits for the client to acknowledge it.</summary>
    public const string EndOfRoundComponentSent = "end_of_round_component_sent";

    /// <summary>The client acknowledged the end-of-round component; the death exit's end-of-round data follows.</summary>
    public const string EndOfRoundComponentAcknowledged = "end_of_round_component_acknowledged";

    /// <summary>The client said it is ready for the end of the round.</summary>
    public const string ReadyToSpectateReceived = "ready_to_spectate_received";

    /// <summary>A frame of the player's character waits: its slots clash with ended ones their client still has.</summary>
    public const string CharacterFrameHeld = "character_frame_held";

    /// <summary>A dodge roll ended a state the player's own game had kept their character in (<see cref="StuckWatch"/>).</summary>
    public const string StuckUntilRoll = "stuck_until_roll";

    /// <summary>The player's connection was removed.</summary>
    public const string ConnectionClosed = "connection_closed";

    /// <summary>A server error dropped the player: they left the raid and keep what is left of the loadout they brought in.</summary>
    public const string LoadoutReturned = "loadout_returned_after_server_error";

    private readonly List<string> _events = [];
    private readonly Dictionary<long, DateTime> _deaths = [];

    /// <summary>The raid's player life events, oldest first.</summary>
    public IReadOnlyList<string> Events => _events;

    /// <summary>Logs a step of a player's life.</summary>
    /// <param name="player">The player's user id.</param>
    /// <param name="step">The step: one of this class's step names, or the name of the call sent to the client.</param>
    /// <param name="world">The raid's world time of the step, in seconds.</param>
    /// <param name="detail">What caused it, when the step has a cause.</param>
    public void Add(long player, string step, double world, string? detail = null)
    {
        DateTime utc = DateTime.UtcNow;
        string since = _deaths.TryGetValue(player, out DateTime death)
            ? string.Create(CultureInfo.InvariantCulture, $" death+{(utc - death).TotalMilliseconds:0}ms")
            : "";
        if (step == Killed)
        {
            _deaths.TryAdd(player, utc);
        }

        _events.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {player} {step}{(detail is null ? "" : " " + detail)} world {world:0.000} utc {utc:yyyy-MM-dd'T'HH:mm:ss.fff'Z'}{since}"));
    }

    /// <summary>Logs the player's character going down, being revived and dying.</summary>
    /// <param name="player">The player.</param>
    /// <param name="worldTime">The raid's world time now, in seconds.</param>
    internal void Watch(RaidPlayer player, Func<double> worldTime)
    {
        PlayerVitals vitals = player.Vitals;
        vitals.StatusChanged += status =>
        {
            switch (status)
            {
                case PlayerStateStatus.Dbno:
                    Add(player.Id, Downed, vitals.DownedAt ?? worldTime(), vitals.DownedCause?.ToString());
                    break;
                case PlayerStateStatus.Alive:
                    Add(player.Id, Revived, worldTime());
                    break;
            }
        };
        vitals.Died += death => Add(player.Id, Killed, death.At, death.Cause.ToString());
    }
}
