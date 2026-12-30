using System.Security.Cryptography;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Transport;

/// <summary>A reliable channel buffer is full; the connection cannot continue.</summary>
/// <param name="message">What overflowed.</param>
public sealed class ReliableOverflowException(string message) : InvalidPacketException(message);

/// <summary>A reliable bunch waiting for its acknowledgement.</summary>
/// <param name="Key">Channel and absolute reliable sequence.</param>
/// <param name="Bunch">The bunch, with its wire sequence.</param>
/// <param name="WireBits">Encoded size.</param>
public sealed record OutgoingBunch(ReliableKey Key, ChannelBunch Bunch, long WireBits)
{
    /// <summary>Whether the peer acknowledged a packet that carried it.</summary>
    public bool Acknowledged { get; set; }

    /// <summary>When it was last sent.</summary>
    public double? LastSentAt { get; set; }

    /// <summary>Packet that last carried it.</summary>
    public int? LastPacket { get; set; }

    /// <summary>Whether it must be resent without waiting for the retry interval.</summary>
    public bool RetryNow { get; set; }

    /// <summary>Number of sends.</summary>
    public int Attempts { get; set; }

    /// <summary>When it was first sent.</summary>
    public double? FirstSentAt { get; set; }

    /// <summary>Packets carrying it that the peer reported as not received.</summary>
    public int Naks { get; set; }

    /// <summary>Packets carrying it that left the packet history without an acknowledgement.</summary>
    public int Evictions { get; set; }

    /// <summary>When it was queued (the sender's <see cref="ReliableSender.Now"/>).</summary>
    public double QueuedAt { get; init; }

    /// <summary>Whether the channel is open for the peer once it has this: it opens the channel, or is the last piece of what does.</summary>
    public bool Opens { get; init; }

    /// <summary>For a piece of an unreliable split bunch: the keys of the first and the last piece. The last one's stands for the whole bunch.</summary>
    public (ReliableKey First, ReliableKey Last)? Pieces { get; init; }

    /// <summary>For a piece of an unreliable split bunch: the key of the piece after it, if it is not the last.</summary>
    public ReliableKey? NextPiece => Pieces is { } pieces && pieces.Last != Key ? Key with { Sequence = Key.Sequence - 1 } : null;

    /// <summary>A short description for diagnostics.</summary>
    /// <param name="now">Current time in seconds.</param>
    /// <returns>The description.</returns>
    public string Describe(double now) =>
        $"channel {Key.Channel} sequence {Key.Sequence} ({WireBits} bits, open {Bunch.Opened}, exports {Bunch.PackageExports}, "
        + $"must-be-mapped {Bunch.MustBeMapped}, close {Bunch.CloseReason?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}): "
        + $"{Attempts} sends over {now - (FirstSentAt ?? now):0.0} s, {Naks} reported lost, {Evictions} unanswered";
}

/// <summary>
/// Reliable delivery of one connection over an interval: how long completed bunches waited and what is still waiting. Each
/// part of a split bunch counts as one.
/// </summary>
/// <param name="Delivered">Reliable bunches completed in the interval.</param>
/// <param name="AverageSeconds">Average time from queueing to completion.</param>
/// <param name="MaxSeconds">Longest time from queueing to completion.</param>
/// <param name="MaxChannel">Channel of the bunch that waited longest.</param>
/// <param name="MaxSendWaitSeconds">Longest time from queueing to the first send.</param>
/// <param name="MaxAttempts">Most sends of one completed bunch.</param>
/// <param name="Backlog">Reliable bunches waiting now.</param>
/// <param name="OldestPendingSeconds">Age of the oldest waiting reliable bunch.</param>
public sealed record DeliveryTimings(
    int Delivered,
    double AverageSeconds,
    double MaxSeconds,
    int MaxChannel,
    double MaxSendWaitSeconds,
    int MaxAttempts,
    int Backlog,
    double OldestPendingSeconds)
{
    /// <summary>The reliable bunches queued in the interval that did not fit into one packet and were split.</summary>
    public OversizedBunches Splits { get; init; }

    /// <summary>The unreliable bunches queued in the interval that did not fit into one packet and were split.</summary>
    public OversizedBunches UnreliableSplits { get; init; }

    /// <summary>The unreliable bunches of the interval that were larger than the engine allows and were not sent.</summary>
    public OversizedBunches Oversized { get; init; }

    /// <summary>Number of unreliable bunches of the interval that were not sent because too many others waited.</summary>
    public int CrowdedOut { get; init; }

    /// <summary>How many unreliable bunches of the interval were not sent, by what they carried; null when all were.</summary>
    public IReadOnlyDictionary<UnreliableContent, int>? Dropped { get; init; }
}

/// <summary>Bunches that did not fit into one packet.</summary>
/// <param name="Count">Number of them.</param>
/// <param name="LargestBits">Payload bits of the largest.</param>
/// <param name="LargestChannel">Channel of the largest.</param>
public readonly record struct OversizedBunches(int Count, long LargestBits, int LargestChannel)
{
    /// <summary>These and one more.</summary>
    /// <param name="bunch">The bunch that did not fit.</param>
    /// <returns>All of them.</returns>
    public OversizedBunches With(ChannelBunch bunch)
    {
        ArgumentNullException.ThrowIfNull(bunch);
        return bunch.PayloadBits > LargestBits
            ? new OversizedBunches(Count + 1, bunch.PayloadBits, bunch.Channel)
            : this with { Count = Count + 1 };
    }
}

/// <summary>Identifies a queued bunch.</summary>
/// <param name="Channel">Channel index.</param>
/// <param name="Sequence">Absolute reliable sequence on that channel, or a negative number for an unreliable bunch.</param>
public readonly record struct ReliableKey(int Channel, int Sequence);

/// <summary>
/// Outgoing reliable delivery: per-channel sequences seeded from the handshake cookie, retries with the
/// same bunch in new packets, and in-order completion per channel when packets are acknowledged.
/// Unreliable bunches are sent once; the sender keeps whether their packet arrived.
/// A reliable bunch that does not fit into one packet is split, an unreliable one is not sent and counts as lost.
/// </summary>
public sealed class ReliableSender
{
    private const int MaxQueuePerChannel = 255;
    private const int MaxRecords = 1024;

    // Unreliable bunches leave half of the records to reliable ones, which must not be missed.
    private const int MaxWaitingUnreliable = MaxRecords / 2;
    private const int MaxAttempts = 64;
    private const int MaxPacketHistory = 256;
    private const int FragmentReserveBits = 512;
    private const int MaxOutcomes = 256;

    private readonly int _seed;
    private readonly double _retryInterval;
    private readonly BunchSplitter _splitter;
    private readonly Dictionary<int, int> _next = [];
    private readonly Dictionary<int, Queue<ReliableKey>> _queues = [];
    private readonly Dictionary<ReliableKey, OutgoingBunch> _records = [];
    private readonly List<ReliableKey> _order = [];
    private readonly Dictionary<int, ReliableKey[]> _packets = [];
    private readonly List<int> _packetOrder = [];
    private readonly HashSet<int> _active = [0];
    private readonly HashSet<int> _closing = [];
    private readonly HashSet<int> _openAcknowledged = [];
    private readonly Dictionary<ReliableKey, bool> _outcomes = [];
    private readonly Queue<ReliableKey> _outcomeOrder = new();
    private int _nextUnreliable;
    private (int Count, double Total, double Max, int MaxChannel, double MaxSendWait, int MaxAttempts) _waits;
    private OversizedBunches _splits;
    private OversizedBunches _unreliableSplits;
    private OversizedBunches _oversized;
    private int _crowdedOut;
    private Dictionary<UnreliableContent, int>? _dropped;
    private int _waitingUnreliable;

    // The piece of an unreliable split bunch that must go in the next packet: the last packet ended with the one before it.
    private ReliableKey? _nextPiece;

    /// <summary>Creates a sender.</summary>
    /// <param name="outgoingSeed">First outgoing packet sequence (from the handshake cookie).</param>
    /// <param name="retryInterval">Seconds before an unacknowledged bunch is resent.</param>
    /// <param name="maxPacketBytes">Largest packet (128 to 1024).</param>
    public ReliableSender(int outgoingSeed, double retryInterval = 1.0, int maxPacketBytes = 1024)
    {
        PacketSequence.Check(outgoingSeed);
        if (!double.IsFinite(retryInterval) || retryInterval <= 0 || maxPacketBytes is < 128 or > 1024)
        {
            throw new InvalidPacketException("Invalid reliable delivery limits");
        }

        _seed = outgoingSeed & (ChannelBunch.SequenceCount - 1);
        _retryInterval = retryInterval;
        _splitter = new BunchSplitter(maxPacketBytes, (maxPacketBytes * 8L) - FragmentReserveBits);
        LastPacket = (outgoingSeed - 1) & PacketSequence.Mask;
        LastAck = LastPacket;
    }

    private ReliableSender(ReliableSender other)
    {
        _seed = other._seed;
        _retryInterval = other._retryInterval;
        _splitter = other._splitter;
        LastPacket = other.LastPacket;
        LastAck = other.LastAck;
        _next = new Dictionary<int, int>(other._next);
        _queues = other._queues.ToDictionary(pair => pair.Key, pair => new Queue<ReliableKey>(pair.Value));
        _records = other._records.ToDictionary(pair => pair.Key, pair => pair.Value with { });
        _order = [.. other._order];
        _packets = other._packets.ToDictionary(pair => pair.Key, pair => pair.Value);
        _packetOrder = [.. other._packetOrder];
        _active = [.. other._active];
        _closing = [.. other._closing];
        _openAcknowledged = [.. other._openAcknowledged];
        _outcomes = new Dictionary<ReliableKey, bool>(other._outcomes);
        _outcomeOrder = new Queue<ReliableKey>(other._outcomeOrder);
        _nextUnreliable = other._nextUnreliable;
        _waits = other._waits;
        _splits = other._splits;
        _unreliableSplits = other._unreliableSplits;
        _oversized = other._oversized;
        _crowdedOut = other._crowdedOut;
        _waitingUnreliable = other._waitingUnreliable;
        _nextPiece = other._nextPiece;
        _dropped = other._dropped is { } dropped ? new Dictionary<UnreliableContent, int>(dropped) : null;
        Now = other.Now;
    }

    /// <summary>Last packet sent.</summary>
    private int LastPacket { get; set; }

    /// <summary>Last packet the peer acknowledged.</summary>
    private int LastAck { get; set; }

    /// <summary>Raid clock for delivery timings, set before the connection's work on each packet and poll.</summary>
    public double Now { get; set; }

    /// <summary>Packets with bunches that the peer has not answered yet; the sender forgets the oldest ones beyond 256.</summary>
    public int UnansweredPackets => _packets.Count;

    /// <summary>Channels whose opening bunch was acknowledged.</summary>
    public IReadOnlySet<int> OpenAcknowledged => _openAcknowledged;

    /// <summary>A deep copy for speculative packet processing.</summary>
    /// <returns>The copy.</returns>
    public ReliableSender Copy() => new(this);

    /// <summary>
    /// Queues a bunch; its reliable sequence is assigned here. One that does not fit into a packet is split
    /// (<see cref="BunchSplitter"/>), each part with a sequence of its own.
    /// </summary>
    /// <param name="bunch">The bunch (its sequence, if set, must be the next one).</param>
    /// <returns>Its key: pending until the whole bunch arrived.</returns>
    public ReliableKey Queue(ChannelBunch bunch)
    {
        ArgumentNullException.ThrowIfNull(bunch);
        int channel = bunch.Channel;
        if (channel is < 0 or >= ChannelBunch.ChannelCount)
        {
            throw new InvalidPacketException("Invalid outgoing channel index");
        }

        if (_closing.Contains(channel) || (channel == 0 && !_active.Contains(channel)))
        {
            throw new InvalidPacketException("Cannot queue data after a channel close");
        }

        if (channel == 0 && bunch.Opened)
        {
            throw new InvalidPacketException("The server cannot reopen the control channel");
        }

        int sequence = _next.GetValueOrDefault(channel, _seed) + 1;
        if (bunch.Sequence is { } requested && requested != (sequence & (ChannelBunch.SequenceCount - 1)))
        {
            throw new InvalidPacketException("Reliable sequence does not match the channel sender");
        }

        bunch = bunch with { Sequence = sequence & (ChannelBunch.SequenceCount - 1) };
        IReadOnlyList<SizedBunch> parts = _splitter.Split(bunch);
        Queue<ReliableKey> queue = _queues.TryGetValue(channel, out Queue<ReliableKey>? existing) ? existing : new Queue<ReliableKey>();
        if (queue.Count + parts.Count > MaxQueuePerChannel || _records.Count + parts.Count > MaxRecords)
        {
            throw new ReliableOverflowException(FormattableString.Invariant(
                $"Reliable channel buffer exhausted: {bunch.PayloadBits} bits in {parts.Count} parts for channel {channel}, {queue.Count} bunches wait there, {_records.Count} in all"));
        }

        if (channel != 0 && bunch.Opened == _active.Contains(channel))
        {
            throw new InvalidPacketException(bunch.Opened ? "Actor channel is already open" : "Actor channel must be opened before sending data");
        }

        // A channel completes its bunches in order, so the whole one is done once its last part is.
        ReliableKey key = new(channel, sequence + parts.Count - 1);
        _next[channel] = key.Sequence;
        _queues[channel] = queue;
        for (int index = 0; index < parts.Count; index++)
        {
            ReliableKey part = new(channel, sequence + index);
            queue.Enqueue(part);
            _records[part] = new OutgoingBunch(part, parts[index].Bunch, parts[index].WireBits) { QueuedAt = Now, Opens = bunch.Opened && part == key };
            _order.Add(part);
        }

        if (parts.Count > 1)
        {
            _splits = _splits.With(bunch);
        }

        if (bunch.Opened)
        {
            _active.Add(channel);
            _openAcknowledged.Remove(channel);
        }

        if (bunch.CloseReason is null)
        {
            return key;
        }

        _closing.Add(channel);
        foreach (ReliableKey unsent in _order.Where(item => item.Channel == channel && item.Sequence < 0 && _records[item].LastSentAt is null).ToArray())
        {
            Settle(unsent, false);
        }

        return key;
    }

    /// <summary>
    /// Queues an unreliable bunch on an open actor channel; it is sent once and never resent. One that does not fit into a
    /// packet goes in pieces, in packets that follow one another, and arrives only if all of them do. One that is larger
    /// than the engine allows, or finds too many others waiting, is not sent at all and counts as lost: a client can always
    /// miss one.
    /// </summary>
    /// <param name="bunch">The bunch (no sequence, name, open or close).</param>
    /// <param name="content">What it carries, to tell which ones were not sent.</param>
    /// <returns>Its key; <see cref="Arrived"/> later tells whether it arrived.</returns>
    public ReliableKey QueueUnreliable(ChannelBunch bunch, UnreliableContent content)
    {
        ArgumentNullException.ThrowIfNull(bunch);
        bunch = bunch with { Name = null };
        if (bunch.Channel is <= 0 or >= ChannelBunch.ChannelCount || bunch.Sequence is not null || bunch.Opened || bunch.CloseReason is not null
            || !_active.Contains(bunch.Channel) || _closing.Contains(bunch.Channel))
        {
            throw new InvalidPacketException("Unreliable data needs an open actor channel");
        }

        IReadOnlyList<SizedBunch> parts = bunch.PayloadBits > SplitBunch.MaxBytes * 8L ? [] : _splitter.Split(bunch);
        if (parts.Count == 0 || _waitingUnreliable + parts.Count > MaxWaitingUnreliable)
        {
            _oversized = parts.Count == 0 ? _oversized.With(bunch) : _oversized;
            _crowdedOut += parts.Count == 0 ? 0 : 1;
            _dropped ??= [];
            _dropped[content] = _dropped.GetValueOrDefault(content) + 1;
            return new ReliableKey(bunch.Channel, --_nextUnreliable);
        }

        ReliableKey first = new(bunch.Channel, _nextUnreliable - 1);
        _nextUnreliable -= parts.Count;
        ReliableKey last = new(bunch.Channel, _nextUnreliable);
        for (int index = 0; index < parts.Count; index++)
        {
            ReliableKey key = first with { Sequence = first.Sequence - index };
            _records[key] = new OutgoingBunch(key, parts[index].Bunch, parts[index].WireBits) { Pieces = parts.Count > 1 ? (first, last) : null };
            _order.Add(key);
        }

        _waitingUnreliable += parts.Count;
        _unreliableSplits = parts.Count > 1 ? _unreliableSplits.With(bunch) : _unreliableSplits;
        return last;
    }

    /// <summary>Whether an unreliable bunch arrived: true or false once its packet was answered, else null (also once forgotten, or never sent).</summary>
    /// <param name="key">Its key.</param>
    /// <returns>The outcome.</returns>
    public bool? Arrived(ReliableKey key) => _outcomes.TryGetValue(key, out bool arrived) ? arrived : null;

    /// <summary>Whether an unreliable bunch that did not fit into one packet is still on its way.</summary>
    /// <param name="key">Its key.</param>
    /// <returns>True while its pieces wait to be sent or answered.</returns>
    public bool PendingInPieces(ReliableKey key) => _records.GetValueOrDefault(key)?.Pieces is not null;

    /// <summary>Whether a queued bunch is still waiting for completion.</summary>
    /// <param name="key">Its key.</param>
    /// <returns>Whether it is pending.</returns>
    public bool Pending(ReliableKey key) => _records.ContainsKey(key);

    /// <summary>How many reliable bunches of a channel the peer has not confirmed yet, each part of a split one counted.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>The number.</returns>
    public int Waiting(int channel) => _queues.GetValueOrDefault(channel)?.Count ?? 0;

    /// <summary>The wire sequence the next bunch on <paramref name="channel"/> will get.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>The sequence.</returns>
    public int NextSequence(int channel) =>
        channel is >= 0 and < ChannelBunch.ChannelCount
            ? (_next.GetValueOrDefault(channel, _seed) + 1) & (ChannelBunch.SequenceCount - 1)
            : throw new InvalidPacketException("Invalid outgoing channel index");

    /// <summary>Whether a bunch waits to be sent now (unsent, due for retry, or to resend at once), whatever its size.</summary>
    /// <param name="now">Current time in seconds.</param>
    /// <returns>True when <see cref="Select"/> would take one with room enough.</returns>
    public bool HasDue(double now) => _order.Any(key => Due(_records[key], now));

    // Unsent, due for retry, or to resend at once; an unreliable bunch goes once.
    private bool Due(OutgoingBunch record, double now) =>
        !record.Acknowledged && (record is not { LastSentAt: { } sentAt, RetryNow: false } || now - sentAt >= _retryInterval)
        && (record.Key.Sequence >= 0 || record.LastSentAt is null);

    /// <summary>Bunches to send now: unsent, due for retry, or to resend at once; within the bit budget.</summary>
    /// <param name="now">Current time in seconds.</param>
    /// <param name="budgetBits">Bits available in the packet.</param>
    /// <param name="limit">Largest number of bunches (1 to 64).</param>
    /// <returns>The selected keys.</returns>
    public IReadOnlyList<ReliableKey> Select(double now, long budgetBits, int limit = 64)
    {
        if (!double.IsFinite(now) || budgetBits < 0 || limit is < 1 or > 64)
        {
            throw new InvalidPacketException("Invalid reliable selection bounds");
        }

        List<ReliableKey> selected = [];
        ReliableKey? nextPiece = _nextPiece;
        foreach (ReliableKey key in nextPiece is { } following ? _order.Prepend(following) : _order)
        {
            OutgoingBunch record = _records[key];
            if (!Due(record, now))
            {
                continue;
            }

            // The pieces of a split bunch follow one another, and those of two never mix.
            if (record.Pieces is { } pieces && key != nextPiece && (key != pieces.First || nextPiece is not null))
            {
                continue;
            }

            if (record.Attempts >= MaxAttempts)
            {
                throw new ReliableOverflowException($"Reliable message retry limit exhausted: {record.Describe(now)}");
            }

            if (record.WireBits > budgetBits)
            {
                continue;
            }

            selected.Add(key);
            budgetBits -= record.WireBits;
            nextPiece = record.Pieces is null ? nextPiece : record.NextPiece;
            if (selected.Count >= limit)
            {
                break;
            }
        }

        return selected;
    }

    /// <summary>The bunches of selected keys.</summary>
    /// <param name="selected">Keys.</param>
    /// <returns>The bunches.</returns>
    public IReadOnlyList<ChannelBunch> Bunches(IEnumerable<ReliableKey> selected) => [.. selected.Select(key => _records[key].Bunch)];

    /// <summary>Records that a packet carrying <paramref name="selected"/> was sent.</summary>
    /// <param name="packetSequence">The packet's sequence (after the last one sent).</param>
    /// <param name="selected">Keys it carried.</param>
    /// <param name="now">Current time in seconds.</param>
    public void Sent(int packetSequence, IReadOnlyList<ReliableKey> selected, double now)
    {
        ArgumentNullException.ThrowIfNull(selected);
        if (PacketSequence.Delta(packetSequence, LastPacket) <= 0 || !double.IsFinite(now))
        {
            throw new InvalidPacketException("Outgoing reliable packet did not advance");
        }

        if (selected.Distinct().Count() != selected.Count)
        {
            throw new InvalidPacketException("Duplicate reliable record in a packet");
        }

        OutgoingBunch[] records = [.. selected.Select(key => _records.GetValueOrDefault(key) ?? throw new InvalidPacketException("Unknown outgoing reliable record"))];
        if (records.Any(record => record.Acknowledged || record.Attempts >= MaxAttempts))
        {
            throw new InvalidPacketException("Completed outgoing reliable record");
        }

        LastPacket = packetSequence;
        foreach (OutgoingBunch record in records)
        {
            record.FirstSentAt ??= now;
            record.LastSentAt = now;
            record.LastPacket = packetSequence;
            record.RetryNow = false;
            record.Attempts++;
        }

        if (selected.Count != 0)
        {
            _packets[packetSequence] = [.. selected];
            _packetOrder.Add(packetSequence);
        }

        // The client joins pieces only from packets that follow one another.
        if (_nextPiece is { } expected && !selected.Contains(expected))
        {
            Settle(expected, false);
        }

        _nextPiece = records.Select(record => record.NextPiece).LastOrDefault(next => next is { } piece && !selected.Contains(piece));

        // Only packet references are evicted; their bunches stay queued and become retryable.
        while (_packets.Count > MaxPacketHistory)
        {
            int oldest = _packetOrder[0];
            _packetOrder.RemoveAt(0);
            foreach (ReliableKey key in _packets[oldest])
            {
                if (_records.GetValueOrDefault(key) is not { Acknowledged: false } record || record.LastPacket != oldest)
                {
                    continue;
                }

                if (key.Sequence < 0)
                {
                    Settle(key, false);
                    continue;
                }

                record.RetryNow = true;
                record.Evictions++;
            }

            _packets.Remove(oldest);
        }
    }

    /// <summary>Applies the peer's acknowledgements; returns bunches completed in channel order.</summary>
    /// <param name="header">The peer's notification header.</param>
    /// <returns>Completed bunches.</returns>
    public IReadOnlyList<OutgoingBunch> Acknowledge(NotificationHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (header.History.Count is < 1 or > NotificationHeader.MaxHistoryWords
            || PacketSequence.Delta(header.Acknowledged, LastPacket) > 0
            || PacketSequence.Delta(header.Acknowledged, LastAck) < 0)
        {
            throw new InvalidPacketException("Invalid reliable packet acknowledgement");
        }

        LastAck = header.Acknowledged;
        foreach (int packet in _packetOrder.ToArray())
        {
            int age = PacketSequence.Delta(header.Acknowledged, packet);
            if (age < 0)
            {
                continue;
            }

            bool received = age < header.History.Count * 32 && ((header.History[age / 32] >> (age % 32)) & 1) != 0;
            foreach (ReliableKey key in _packets[packet])
            {
                if (!_records.TryGetValue(key, out OutgoingBunch? record))
                {
                    continue;
                }

                if (key.Sequence < 0)
                {
                    Settle(key, received);
                }
                else if (received)
                {
                    record.Acknowledged = true;
                }
                else if (!record.Acknowledged && record.LastPacket == packet)
                {
                    record.RetryNow = true;
                    record.Naks++;
                }
            }

            _packets.Remove(packet);
            _packetOrder.Remove(packet);
        }

        List<OutgoingBunch> delivered = [];
        foreach ((int channel, Queue<ReliableKey> queue) in _queues)
        {
            while (queue.Count != 0 && _records[queue.Peek()].Acknowledged)
            {
                ReliableKey key = queue.Dequeue();
                OutgoingBunch record = _records[key];
                _records.Remove(key);
                delivered.Add(record);
                CountWait(record);
                if (record.Opens)
                {
                    _openAcknowledged.Add(channel);
                }

                if (record.Bunch.CloseReason is null)
                {
                    continue;
                }

                _active.Remove(channel);
                _closing.Remove(channel);
                _openAcknowledged.Remove(channel);
            }

            // Only channels with waiting bunches keep a queue: every packet with bunches copies them.
            if (queue.Count == 0)
            {
                _queues.Remove(channel);
            }
        }

        _order.RemoveAll(key => !_records.ContainsKey(key));
        foreach (int packet in _packetOrder.ToArray())
        {
            ReliableKey[] keys = [.. _packets[packet].Where(key => _records.TryGetValue(key, out OutgoingBunch? record) && !record.Acknowledged)];
            if (keys.Length == 0)
            {
                _packets.Remove(packet);
                _packetOrder.Remove(packet);
            }
            else
            {
                _packets[packet] = keys;
            }
        }

        return delivered;
    }

    /// <summary>The delivery timings since the last call, and what waits now; starts a new interval.</summary>
    /// <returns>The timings.</returns>
    public DeliveryTimings TakeTimings()
    {
        OutgoingBunch[] waiting = [.. _records.Values.Where(record => record.Key.Sequence >= 0)];
        (int count, double total, double max, int channel, double sendWait, int attempts) = _waits;
        (OversizedBunches splits, OversizedBunches unreliableSplits) = (_splits, _unreliableSplits);
        (OversizedBunches oversized, int crowdedOut, Dictionary<UnreliableContent, int>? dropped) = (_oversized, _crowdedOut, _dropped);
        (_waits, _splits, _unreliableSplits, _oversized, _crowdedOut, _dropped) = (default, default, default, default, 0, null);
        return new DeliveryTimings(count, count == 0 ? 0 : total / count, max, channel, sendWait, attempts, waiting.Length,
            waiting.Length == 0 ? 0 : Now - waiting.Min(record => record.QueuedAt))
        {
            Splits = splits,
            UnreliableSplits = unreliableSplits,
            Oversized = oversized,
            CrowdedOut = crowdedOut,
            Dropped = dropped,
        };
    }

    private void CountWait(OutgoingBunch record)
    {
        double wait = Now - record.QueuedAt;
        (int count, double total, double max, int channel, double sendWait, int attempts) = _waits;
        _waits = (count + 1, total + wait, Math.Max(max, wait), wait > max ? record.Key.Channel : channel,
            Math.Max(sendWait, (record.FirstSentAt ?? Now) - record.QueuedAt), Math.Max(attempts, record.Attempts));
    }

    // An unreliable bunch's packet was answered (or forgotten): it leaves the queue and its outcome is kept a while. A split
    // one arrived with its last piece, since the pieces are answered in order, and is lost with any of them.
    private void Settle(ReliableKey key, bool arrived)
    {
        if (!_records.TryGetValue(key, out OutgoingBunch? record))
        {
            return;
        }

        (ReliableKey first, ReliableKey last) = arrived ? (key, key) : record.Pieces ?? (key, key);
        for (int sequence = first.Sequence; sequence >= last.Sequence; sequence--)
        {
            ReliableKey piece = key with { Sequence = sequence };
            _waitingUnreliable -= _records.Remove(piece) ? 1 : 0;
            _order.Remove(piece);
            _nextPiece = _nextPiece == piece ? null : _nextPiece;
        }

        if (arrived && record.NextPiece is not null)
        {
            return;
        }

        _outcomes[last] = arrived;
        _outcomeOrder.Enqueue(last);
        while (_outcomeOrder.Count > MaxOutcomes)
        {
            _outcomes.Remove(_outcomeOrder.Dequeue());
        }
    }
}

/// <summary>
/// Incoming reliable delivery: per-channel ordering with a bounded buffer for early bunches, duplicate
/// and conflict detection for retransmissions, joining of split bunches, and channel ownership (only the server
/// registers actor channels).
/// </summary>
public sealed class ReliableReceiver
{
    private const int Window = 256;
    private const int MaxQueued = 255;
    private const int MaxSeen = 255;
    private const int Half = ChannelBunch.SequenceCount / 2;

    private readonly int _seed;
    private readonly Dictionary<int, IncomingChannel> _channels = [];

    /// <summary>Creates a receiver.</summary>
    /// <param name="incomingSeed">First incoming packet sequence (from the handshake cookie).</param>
    public ReliableReceiver(int incomingSeed)
    {
        PacketSequence.Check(incomingSeed);
        _seed = incomingSeed & (ChannelBunch.SequenceCount - 1);
        _channels[0] = new IncomingChannel(ChannelName.Control, _seed, false);
    }

    private ReliableReceiver(ReliableReceiver other)
    {
        _seed = other._seed;
        Packet = other.Packet;
        _channels = other._channels.ToDictionary(pair => pair.Key, pair => pair.Value.Copy());
    }

    /// <summary>
    /// Sequence of the packet whose bunches are received, for the pieces of unreliable split bunches: they carry no
    /// sequence of their own and come in one packet after the other.
    /// </summary>
    public int Packet { get; set; }

    /// <summary>A deep copy for speculative packet processing.</summary>
    /// <returns>The copy.</returns>
    public ReliableReceiver Copy() => new(this);

    /// <summary>Number of reliable bunches delivered on a channel so far.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>The count (0 for an unknown channel).</returns>
    public int Delivered(int channel) => _channels.TryGetValue(channel, out IncomingChannel? current) ? current.Sequence - _seed : 0;

    /// <summary>Whether bunches on an actor channel are accepted (or were, before it closed).</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>Whether the channel was registered.</returns>
    public bool IsRegistered(int channel) => _channels.ContainsKey(channel);

    /// <summary>Accepts bunches on an actor channel the server opened.</summary>
    /// <param name="channel">Channel index.</param>
    public void RegisterActor(int channel)
    {
        if (channel is < 1 or >= ChannelBunch.ChannelCount)
        {
            throw new InvalidPacketException("Invalid actor channel index");
        }

        IncomingChannel? current = _channels.GetValueOrDefault(channel);
        if (current is { Closed: false })
        {
            throw new InvalidPacketException("Actor channel is already bound");
        }

        _channels[channel] = new IncomingChannel(ChannelName.Actor, current?.Sequence ?? _seed, true, current?.Seen);
    }

    /// <summary>Stops accepting new bunches on an actor channel.</summary>
    /// <param name="channel">Channel index.</param>
    public void CloseActor(int channel)
    {
        if (channel is < 1 or >= ChannelBunch.ChannelCount || _channels.GetValueOrDefault(channel) is not { Closed: false } current)
        {
            throw new InvalidPacketException("No live actor channel to close");
        }

        current.Closed = true;
        current.Queued.Clear();
        (current.Split, current.SplitUnreliable) = (null, null);
    }

    /// <summary>
    /// Receives a bunch; returns the bunches now deliverable in order (none for duplicates or early ones). A split bunch is
    /// delivered whole, with its last piece.
    /// </summary>
    /// <param name="bunch">The bunch.</param>
    /// <returns>Deliverable bunches.</returns>
    public IReadOnlyList<ChannelBunch> Receive(ChannelBunch bunch)
    {
        ArgumentNullException.ThrowIfNull(bunch);
        bunch.Validate();
        IncomingChannel current = _channels.GetValueOrDefault(bunch.Channel) ?? throw new InvalidPacketException("Bunch for a channel that is not open");
        if (bunch.Name is { } name && name != current.Name)
        {
            throw new InvalidPacketException("Incoming channel type changed");
        }

        if (bunch.Channel != 0 && bunch.MustBeMapped)
        {
            throw new InvalidPacketException("Client actor bunches cannot carry must-map dependencies");
        }

        if (bunch.Sequence is not { } wire)
        {
            return current is not { Closed: false, Opened: true } || bunch is not { Opened: false, CloseReason: null }
                ? throw new InvalidPacketException("Unreliable data cannot open or close a channel")
                : JoinUnreliable(current, bunch) is { } whole ? [whole] : [];
        }

        int delta = (wire - (current.Sequence & (ChannelBunch.SequenceCount - 1))) & (ChannelBunch.SequenceCount - 1);
        if (delta == Half)
        {
            throw new InvalidPacketException("Ambiguous reliable sequence");
        }

        delta = delta < Half ? delta : delta - ChannelBunch.SequenceCount;
        int absolute = current.Sequence + delta;
        byte[] fingerprint = Fingerprint(bunch);
        if (delta <= 0)
        {
            return current.Seen.TryGetValue(absolute, out byte[]? seen) && !seen.AsSpan().SequenceEqual(fingerprint)
                ? throw new InvalidPacketException("Conflicting reliable retransmission")
                : [];
        }

        if (current.Closed)
        {
            throw new InvalidPacketException("New data after a channel close");
        }

        if (delta > Window)
        {
            throw new ReliableOverflowException("Incoming reliable window exhausted");
        }

        if (current.Queued.TryGetValue(absolute, out (ChannelBunch Bunch, byte[] Fingerprint) queued))
        {
            return queued.Fingerprint.AsSpan().SequenceEqual(fingerprint) ? [] : throw new InvalidPacketException("Conflicting queued retransmission");
        }

        if (delta > 1 && current.Queued.Count >= MaxQueued)
        {
            throw new ReliableOverflowException("Incoming reliable buffer exhausted");
        }

        if (bunch.Opened && (current.Opened || delta != 1))
        {
            throw new InvalidPacketException("Peer reopened a channel or opened one out of order");
        }

        if (!current.Opened && delta == 1 && !bunch.Opened)
        {
            throw new InvalidPacketException("The control channel must open before its first message");
        }

        current.Queued[absolute] = (bunch, fingerprint);
        List<ChannelBunch> result = [];
        while (current.Queued.Remove(current.Sequence + 1, out (ChannelBunch Bunch, byte[] Fingerprint) next))
        {
            current.Sequence++;
            current.Opened |= next.Bunch.Opened;
            current.Seen[current.Sequence] = next.Fingerprint;
            current.SeenOrder.Enqueue(current.Sequence);
            while (current.Seen.Count > MaxSeen)
            {
                current.Seen.Remove(current.SeenOrder.Dequeue());
            }

            if (JoinReliable(current, next.Bunch) is { } whole)
            {
                result.Add(whole);
            }

            if (next.Bunch.CloseReason is null)
            {
                continue;
            }

            current.Closed = true;
            current.Queued.Clear();
            (current.Split, current.SplitUnreliable) = (null, null);
            break;
        }

        return result;
    }

    // A channel's reliable bunches come in order and without gaps, so the pieces of a split one must follow one another.
    private static ChannelBunch? JoinReliable(IncomingChannel channel, ChannelBunch bunch)
    {
        bool goesOn = bunch.Piece is { First: false };
        if (goesOn != channel.Split is not null)
        {
            throw new BrokenSplitBunchException("The pieces of a split bunch do not follow one another");
        }

        if (bunch.Piece is not { } piece)
        {
            return bunch;
        }

        ChannelBunch? whole = piece.Last ? channel.Split?.Whole(bunch) ?? bunch with { Piece = null } : null;
        channel.Split = piece.Last ? null : channel.Split?.With(bunch, 0) ?? SplitBunch.Begin(bunch, 0);
        return whole;
    }

    // The pieces of an unreliable split bunch come in the same packet or the next one. With one of them lost, the others are
    // of no use, as any lost unreliable bunch.
    private ChannelBunch? JoinUnreliable(IncomingChannel channel, ChannelBunch bunch)
    {
        if (bunch.Piece is not { } piece)
        {
            return bunch;
        }

        SplitBunch? begun = channel.SplitUnreliable is { } split && !piece.First && PacketSequence.Delta(Packet, split.Packet) is 0 or 1 ? split : null;
        channel.SplitUnreliable = null;
        if (begun is null && !piece.First)
        {
            return null;
        }

        if (piece.Last)
        {
            return begun?.Whole(bunch) ?? bunch with { Piece = null };
        }

        channel.SplitUnreliable = begun?.With(bunch, Packet) ?? SplitBunch.Begin(bunch, Packet);
        return null;
    }

    private static byte[] Fingerprint(ChannelBunch bunch)
    {
        BitWriter writer = new();
        bunch.Write(writer, 1024);
        writer.WriteBits((ulong)writer.Length & 0xFFFF, 16);
        return SHA256.HashData(writer.ToArray());
    }

    private sealed class IncomingChannel(ChannelName name, int sequence, bool opened, Dictionary<int, byte[]>? seen = null)
    {
        public ChannelName Name { get; } = name;

        public int Sequence { get; set; } = sequence;

        public bool Opened { get; set; } = opened;

        public bool Closed { get; set; }

        /// <summary>The reliable split bunch whose pieces are arriving, at most one at a time.</summary>
        public SplitBunch? Split { get; set; }

        /// <summary>The unreliable split bunch whose pieces are arriving, at most one at a time.</summary>
        public SplitBunch? SplitUnreliable { get; set; }

        public Dictionary<int, (ChannelBunch Bunch, byte[] Fingerprint)> Queued { get; } = [];

        public Dictionary<int, byte[]> Seen { get; } = seen is null ? [] : new Dictionary<int, byte[]>(seen);

        public Queue<int> SeenOrder { get; private init; } = new(seen is null ? [] : seen.Keys.Order());

        public IncomingChannel Copy()
        {
            IncomingChannel copy = new(Name, Sequence, Opened, Seen)
            {
                Closed = Closed,
                Split = Split,
                SplitUnreliable = SplitUnreliable,
                SeenOrder = new Queue<int>(SeenOrder),
            };
            foreach ((int sequence, (ChannelBunch, byte[]) item) in Queued)
            {
                copy.Queued[sequence] = item;
            }

            return copy;
        }
    }
}
