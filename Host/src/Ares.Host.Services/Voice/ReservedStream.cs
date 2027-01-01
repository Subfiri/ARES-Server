namespace Ares.Host.Services.Voice;

/// <summary>
/// One reserved audio stream of a listener: the SSRC on which the server forwards one other participant's audio at a
/// time. Sequence numbers and timestamps continue across speaker changes, so the listener's decoder sees one stream.
/// </summary>
/// <param name="ssrc">The stream's SSRC from the listener's <c>join_res</c>.</param>
internal sealed class ReservedStream(uint ssrc)
{
    private const int SamplesPerMillisecond = 48;
    private const uint FrameSamples = 60 * SamplesPerMillisecond;

    private int _sequenceOffset;
    private uint _timestampOffset;
    private ushort _lastSequence = (ushort)Random.Shared.Next();
    private uint _lastTimestamp = (uint)Random.Shared.Next();
    private long _lastSent;
    private bool _rebase = true;
    private bool _used;

    /// <summary>The stream's SSRC.</summary>
    internal uint Ssrc { get; } = ssrc;

    /// <summary>The participant whose audio the stream carries; null when free.</summary>
    internal VoiceParticipant? Speaker { get; private set; }

    /// <summary>Gives the stream to <paramref name="speaker"/>; the next packet continues the stream's numbering.</summary>
    internal void Assign(VoiceParticipant speaker)
    {
        ArgumentNullException.ThrowIfNull(speaker);
        Speaker = speaker;
        _rebase = true;
    }

    /// <summary>Frees the stream.</summary>
    internal void Release() => Speaker = null;

    /// <summary>Maps a packet of <see cref="Speaker"/> onto this stream's sequence numbers and timestamps.</summary>
    internal (ushort Sequence, uint Timestamp) Map(ushort sequence, uint timestamp, long now, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (_rebase)
        {
            double elapsedMs = _used ? Math.Max(0, time.GetElapsedTime(_lastSent, now).TotalMilliseconds) : 0;
            uint gap = _used ? Math.Max(FrameSamples, (uint)Math.Min(elapsedMs * SamplesPerMillisecond, int.MaxValue)) : 0;
            _sequenceOffset = (ushort)(_lastSequence + 1 - sequence);
            _timestampOffset = _lastTimestamp + gap - timestamp;
            _rebase = false;
            _used = true;
        }

        ushort mappedSequence = (ushort)(sequence + _sequenceOffset);
        uint mappedTimestamp = timestamp + _timestampOffset;
        if ((short)(mappedSequence - _lastSequence) > 0)
        {
            _lastSequence = mappedSequence;
            _lastTimestamp = mappedTimestamp;
        }

        _lastSent = now;
        return (mappedSequence, mappedTimestamp);
    }
}
