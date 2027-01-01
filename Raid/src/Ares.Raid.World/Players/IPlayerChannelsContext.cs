using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// What a family of world actors (see <see cref="IPlayerFamily"/>), the pawn frames (see <see cref="PlayerPawnFrames"/>)
/// and the departure (see <see cref="PlayerDeparture"/>) see of the rest of a player's channels.
/// </summary>
internal interface IPlayerChannelsContext
{
    /// <summary>The raid.</summary>
    RaidWorld Raid { get; }

    /// <summary>The player's raid state: inventory, weapons and profiles.</summary>
    RaidPlayer Member { get; }

    /// <summary>The player's actors.</summary>
    WorldPlayer Player { get; }

    /// <summary>Where the actor delivery stands.</summary>
    DeliveryPhase Phase { get; }

    /// <summary>Latest client input frame read; input ahead of the raid's clock is not (<see cref="InputPace"/>).</summary>
    uint? InputFrame { get; }

    /// <summary>The object the client focuses in its latest input frame (its prompt shows), or 0.</summary>
    ulong InputFocus { get; }

    /// <summary>The character position the client predicted in its latest input frame, if any.</summary>
    Vector3D? InputPosition { get; }

    /// <summary>The heading of the client's control rotation in its latest input frame, in radians, if any.</summary>
    double? InputYaw { get; }

    /// <summary>
    /// Where the player is for relevance: an operator teleport's destination, else the latest reported position, else
    /// the spawn.
    /// </summary>
    Vector3D RelevancePosition { get; }

    /// <summary>
    /// Whether the client shows a level: a cell while the client reports it visible, the persistent level always (the
    /// client has loaded it before it joins).
    /// </summary>
    /// <param name="level">Level (cell) name; the map package for the persistent level.</param>
    /// <returns>True while it does.</returns>
    bool LevelVisible(string level);

    /// <summary>Goes up whenever <see cref="LevelVisible"/> changes for a level, so that nobody has to ask for each again to notice.</summary>
    int LevelRevision { get; }

    /// <summary>
    /// The placed levels the client reported (<see cref="PlacedLevel"/>), by package, each with the package name the client
    /// has it under: objects in it are exported under that name.
    /// </summary>
    IReadOnlyDictionary<string, string> PlacedLevelNames { get; }

    /// <summary>Whether the player moved on after a press, which stops what they hold (<see cref="InputHistory.MovedSince"/>).</summary>
    /// <param name="press">Input frame of the press.</param>
    /// <returns>True when a later frame moves.</returns>
    bool MovedSince(uint press);

    /// <summary>The movement axes and buttons of an input frame.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The movement input, or null when the frame did not arrive or is no longer kept.</returns>
    MovementInput? Movement(uint frame);

    /// <summary>The client has these objects named: calls and properties sent to it may refer to them by their ids.</summary>
    /// <param name="objects">The objects' ids.</param>
    void MapObjects(IEnumerable<ulong> objects);

    /// <summary>Whether the client has an object named (see <see cref="MapObjects"/>).</summary>
    /// <param name="guid">The object's id.</param>
    /// <returns>True when calls and properties may refer to it.</returns>
    bool Mapped(ulong guid);

    /// <summary>Whether the client has an ARC, so that other actors may name it.</summary>
    /// <param name="arc">ARC index.</param>
    /// <returns>True while it does.</returns>
    bool HasArc(int arc);

    /// <summary>Whether the client has an item lying in the raid, so that a ping may name it.</summary>
    /// <param name="pickup">Pickup index.</param>
    /// <returns>True while it does.</returns>
    bool HasPickup(int pickup);

    /// <summary>Whether the client has an extraction capsule, so that a ping may be on it.</summary>
    /// <param name="capsule">The capsule.</param>
    /// <returns>True while it does.</returns>
    bool HasCapsule(MultiProbeCapsule capsule);

    /// <summary>Whether the client has a loot container.</summary>
    /// <param name="container">Container index.</param>
    /// <returns>True once it does.</returns>
    bool HasLoot(int container);

    /// <summary>Whether the client has a crashed ARC wreck.</summary>
    /// <param name="wreck">Wreck index.</param>
    /// <returns>True once it does.</returns>
    bool HasCrashedArc(int wreck);

    /// <summary>Crashed ARC wrecks whose state reached the client.</summary>
    int CrashedArcsReady { get; }

    /// <summary>Which opening of another player's character the client has: one closed and opened again has another number.</summary>
    /// <param name="player">User id.</param>
    /// <returns>The number, or null while the client does not have the character.</returns>
    int? CharacterOpening(long player);

    /// <summary>
    /// Sends no pawn frame before a time, so the client keeps its interaction's ending long enough to play it (replaces
    /// an earlier hold).
    /// </summary>
    /// <param name="until">Raid clock.</param>
    void HoldFrames(double until);

    /// <summary>
    /// Extends the time before which no pawn frame is sent, so the client keeps its interaction's ending long enough to
    /// play it (keeps a later hold).
    /// </summary>
    /// <param name="until">Raid clock.</param>
    void ExtendFrameHold(double until);

    /// <summary>
    /// The character's pawn frames show an interaction the server runs for it (a container search, a descend hold),
    /// times in raid world seconds (replaces an earlier one).
    /// </summary>
    /// <param name="interaction">The interaction.</param>
    void RunInteraction(PawnInteraction interaction);

    /// <summary>The server-run interaction, if any, ended successfully: the pawn frames show it succeeded.</summary>
    void SucceedInteraction();

    /// <summary>Whether the client has the character's interactor named, so it takes the interaction calls on it.</summary>
    bool InteractorExported { get; }

    /// <summary>The interactions that are special to the character, as its client was last told.</summary>
    SpecialAccess Access { get; }

    /// <summary>Tells the client which interactions are special to its character, once its interactor is named.</summary>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="access">The interactions, which the client must have named.</param>
    void ShowAccess(ReliableSender sender, SpecialAccess access);

    /// <summary>Names the character's interactor to the client once; it counts as named once acknowledged.</summary>
    /// <param name="sender">The connection's sender.</param>
    void ExportInteractor(ReliableSender sender);

    /// <summary>Numbers a new server-run interaction.</summary>
    /// <returns>Its sequence number.</returns>
    uint NextInteractionSequence();

    /// <summary>
    /// Other players see the character start a new interaction: it lines up until its start time, then runs; a press
    /// succeeds at its given time.
    /// </summary>
    /// <param name="interaction">The interaction at its first event, times in raid world seconds; it gets the next number.</param>
    /// <param name="succeedsAt">When a press succeeds, in raid world seconds; null when a later event ends it.</param>
    /// <param name="node">What the interaction plays in the interact node (a root-motion interaction), or null.</param>
    void ShowInteraction(PawnInteraction interaction, double? succeedsAt, InteractNodeSource? node = null);

    /// <summary>The interaction other players see, if any, moves on to an event (restaged, succeeded or failed).</summary>
    /// <param name="event">The event.</param>
    void ShownInteractionEvent(LastInteractionEvent @event);

    /// <summary>Whether the client has an interaction the server gave it (a loot container's search, a door's button).</summary>
    /// <param name="interaction">The interaction component.</param>
    /// <returns>True while the client has it.</returns>
    bool HasInteraction(ulong interaction);

    /// <summary>A request of an input frame changed the inventory: no pawn frame before that frame goes out.</summary>
    /// <param name="frame">Input frame.</param>
    void InventoryChangedAt(uint frame);

    /// <summary>The character climbs a ladder from an input frame on.</summary>
    /// <param name="frame">Input frame of the press.</param>
    /// <param name="ladder">Ladder index.</param>
    /// <param name="topEntry">Whether the climb starts at the top.</param>
    void Climb(uint frame, int ladder, bool topEntry);

    /// <summary>The character rides a zipline from an input frame on.</summary>
    /// <param name="frame">Input frame of the attach press.</param>
    /// <param name="line">The line.</param>
    void RideZipline(uint frame, ZiplineLine line);

    /// <summary>Winds of the Frigate stop for the character from its next frame on: its client knows of it by now.</summary>
    /// <param name="stopped">All winds that blow no more, a bit for each by its index.</param>
    /// <returns>False while nothing moves the character yet.</returns>
    bool StopShipWinds(uint stopped);

    /// <summary>Whether a family lets the client use an interaction target it focuses: pawn frames keep it as their focus.</summary>
    /// <param name="target">The focused object.</param>
    /// <returns>True when some family's target is usable now.</returns>
    bool FocusUsable(ulong target);

    /// <summary>Whether a family runs an interaction for the character: a breach, a container search or a descend hold.</summary>
    bool InteractionRunning { get; }

    /// <summary>Logs a press no family acted on when its target is no interaction the server gave the client.</summary>
    /// <param name="request">The request.</param>
    void LogUnhandled(InteractionRequest request);

    /// <summary>
    /// How this client can name what dealt a hit: the ARC while the client has it, the projectile's class default object once
    /// the client has it named (the names are queued the first time); none otherwise.
    /// </summary>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="source">Where the hit came from.</param>
    /// <returns>The instigator and the causer.</returns>
    (NetObjectReference Instigator, NetObjectReference Causer) HitNames(ReliableSender sender, PlayerHitSource source);

    /// <summary>Queues a call on the client's player controller.</summary>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="function">The client function.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <param name="reliable">Whether the call goes reliably; an unreliable one may be lost.</param>
    void QueueControllerCall(ReliableSender sender, string function, Dictionary<string, object?> parameters, bool reliable = true);

    /// <summary>The character's life state as its client was last shown it.</summary>
    PlayerStateStatus LifeShown { get; }

    /// <summary>The player's own loot ends: their search stops and the container or body they have open closes.</summary>
    void ReleaseLoot();

    /// <summary>
    /// Names the animation sequences every client is named (<see cref="RaidEmotes.Animations"/>) the first time it is asked;
    /// the animation data of those emotes may be sent once these bunches are delivered.
    /// </summary>
    /// <param name="sender">The connection's reliable sender.</param>
    /// <returns>The bunches naming them.</returns>
    ReliableKey[] ExportEmoteAnimations(ReliableSender sender);

    /// <summary>
    /// Names the other animation sequences of emotes to the client (<see cref="RaidEmotes.OtherAnimations"/>), each once; asked
    /// again until the client has them all.
    /// </summary>
    /// <param name="sender">The connection's reliable sender.</param>
    /// <param name="emotes">The emotes.</param>
    /// <returns>Whether the client has all of them, so that the emotes' animation data may be sent.</returns>
    bool NameEmotes(ReliableSender sender, IEnumerable<EmoteDefinition> emotes);
}
