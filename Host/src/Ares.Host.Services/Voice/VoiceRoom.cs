using Ares.Structs.Backend.Voice;

namespace Ares.Host.Services.Voice;

/// <summary>
/// One voice room (a raid's proximity room, a squad or a party): its participants and the forwarding of each one's
/// audio to the listeners that subscribed to it and have not blocked it. Listeners hear up to
/// <see cref="RtcSignalling.ReservedAudioStreams"/> speakers at once.
/// </summary>
internal sealed class VoiceRoom(string id, VoiceServer server)
{
    /// <summary>How long a reserved stream stays with a speaker after their last speech before another speaker may take it.</summary>
    internal static TimeSpan StreamHoldTime { get; } = TimeSpan.FromSeconds(1);

    /// <summary>How long after their last speech a participant counts as no longer speaking.</summary>
    private static readonly TimeSpan s_speakingHoldTime = TimeSpan.FromMilliseconds(800);

    /// <summary>Opus payloads up to this size are silence (DTX/comfort noise), not speech, when a packet carries no audio level.</summary>
    private const int SilencePayloadBytes = 20;

    /// <summary>Audio levels (-dBov) up to this value are speech; quieter ones are background.</summary>
    private const int SpeechLevel = 50;

    private readonly Lock _gate = new();
    private readonly List<VoiceParticipant> _participants = [];
    private int _nextBlock;
    private VoiceParticipant? _dominant;

    /// <summary>Room name.</summary>
    internal string Id { get; } = id;

    /// <summary>Whether nobody is in the room.</summary>
    internal bool IsEmpty
    {
        get
        {
            lock (_gate)
            {
                return _participants.Count == 0;
            }
        }
    }

    /// <summary>A snapshot of the participants.</summary>
    internal IReadOnlyList<VoiceParticipant> Participants
    {
        get
        {
            lock (_gate)
            {
                return [.. _participants];
            }
        }
    }

    /// <summary>The participant with id <paramref name="userToken"/>, if any.</summary>
    internal VoiceParticipant? Find(string userToken)
    {
        if (string.IsNullOrEmpty(userToken))
        {
            return null;
        }

        lock (_gate)
        {
            return _participants.FirstOrDefault(participant => participant.UserToken == userToken);
        }
    }

    /// <summary>Adds a participant and answers its join with <c>join_res</c>.</summary>
    internal VoiceParticipant Join(VoiceConnection connection, string userToken)
    {
        lock (_gate)
        {
            VoiceParticipant participant = new(this, connection, userToken, _nextBlock++);
            List<string> users = [.. _participants.Where(other => other.Announced).Select(other => VoiceConnection.Json(other.Description()))];
            _participants.Add(participant);
            connection.Send(new RtcJoinResponse(
                AbortOnInactivity: true,
                new RtcCrypto(""),
                new RtcFingerprint(server.Certificate.Fingerprint),
                new RtcIce(participant.IcePassword, [], participant.IceFragment),
                server.MediaAddress.ToString(),
                "::ffff:" + server.MediaAddress,
                MaxAverageBitrate: 0,
                RtcSignalling.ServerOptions,
                PacketTime: 60,
                [.. participant.Streams.Select(stream => new RtcReservedAudioStream(stream.Ssrc))],
                SslTcpPort: server.MediaPort,
                new RtcOwnSsrcs(participant.AudioSsrc, participant.AudioSsrc + 1, participant.AudioSsrc + 5,
                    [participant.AudioSsrc + 2, participant.AudioSsrc + 3, participant.AudioSsrc + 4],
                    [participant.AudioSsrc + 6, participant.AudioSsrc + 7, participant.AudioSsrc + 8]),
                Status: 0,
                participant.Stream(withStatus: true),
                TcpPort: 0,
                server.MediaPort,
                userToken,
                users,
                new RtcVideo([]),
                VideoMaxBitrateP2P: 800000,
                VideoMaxSize: 0));
            return participant;
        }
    }

    /// <summary>Tells everyone (the participant included) that <paramref name="participant"/> is in the room, once.</summary>
    /// <returns>Whether this call announced it.</returns>
    internal bool Announce(VoiceParticipant participant)
    {
        lock (_gate)
        {
            if (participant.Announced || !_participants.Contains(participant))
            {
                return false;
            }

            participant.Announced = true;
            string message = VoiceConnection.Json(participant.Description());
            foreach (VoiceParticipant other in _participants)
            {
                other.Connection.SendText(message);
            }

            participant.Connection.Send(new RtcNetworkStatus(0, 0, participant.UserToken));
            return true;
        }
    }

    /// <summary>Removes a participant; the others hear that it left.</summary>
    /// <returns>Whether it was in the room.</returns>
    internal bool Leave(VoiceParticipant participant, string reason)
    {
        lock (_gate)
        {
            if (!_participants.Remove(participant))
            {
                return false;
            }

            foreach (VoiceParticipant other in _participants)
            {
                other.ReleaseStream(participant);
                if (participant.Announced)
                {
                    other.Connection.Send(new RtcUserLeft(participant.UserToken));
                }
            }

            if (_dominant == participant)
            {
                _dominant = null;
            }
        }

        server.Left(this, participant, reason);
        return true;
    }

    /// <summary><c>subscribe</c>: <paramref name="listener"/> wants <paramref name="senderToken"/>'s audio.</summary>
    internal void Subscribe(VoiceParticipant listener, string senderToken, bool audio)
    {
        if (string.IsNullOrWhiteSpace(senderToken))
        {
            return;
        }

        lock (_gate)
        {
            if (!audio)
            {
                _ = listener.Subscribed.Remove(senderToken);
                return;
            }

            if (listener.Subscribed.Add(senderToken) && _participants.Any(other => other.UserToken == senderToken))
            {
                listener.Connection.Send(new RtcAudioOnly(1, "unsupported", 6, RtcSignalling.DefaultStreamId, senderToken));
            }
        }
    }

    /// <summary><c>block</c>: <paramref name="listener"/> stops or resumes hearing <paramref name="senderToken"/>.</summary>
    internal void Block(VoiceParticipant listener, string senderToken, bool block)
    {
        if (string.IsNullOrWhiteSpace(senderToken))
        {
            return;
        }

        lock (_gate)
        {
            if (!block)
            {
                _ = listener.Blocked.Remove(senderToken);
                return;
            }

            _ = listener.Blocked.Add(senderToken);
            if (_participants.FirstOrDefault(other => other.UserToken == senderToken) is { } sender)
            {
                listener.ReleaseStream(sender);
            }
        }
    }

    /// <summary><c>mute_audio</c>: everyone hears the participant's new microphone state.</summary>
    internal void Mute(VoiceParticipant participant, bool muted, int reason)
    {
        lock (_gate)
        {
            participant.IsMuted = muted;
            participant.MutedReason = reason;
            RtcMuteAudio message = new(muted, reason, RtcSignalling.DefaultStreamId, participant.UserToken);
            foreach (VoiceParticipant other in _participants)
            {
                other.Connection.Send(message);
            }
        }
    }

    /// <summary>
    /// Forwards one decrypted RTP packet of <paramref name="speaker"/> to every listener that may hear it, on that
    /// listener's reserved stream for the speaker, with the speaker's audio SSRC as CSRC. The client subscribes to itself
    /// too: it does not play its own audio but drives its own talking indicator from it.
    /// </summary>
    internal void Forward(VoiceParticipant speaker, byte[] packet, long now)
    {
        int? level = Media.Rtp.AudioLevel(packet);
        speaker.Counters.CountLevel(level);
        bool speech = level is { } value ? value <= SpeechLevel : Media.Rtp.PayloadLength(packet) > SilencePayloadBytes;
        ushort sequence = Media.Rtp.Sequence(packet);
        uint timestamp = Media.Rtp.Timestamp(packet);
        TimeProvider time = server.Time;
        lock (_gate)
        {
            if (speech)
            {
                speaker.LastSpeech = now;
                if (!speaker.Speaking)
                {
                    speaker.Speaking = true;
                    speaker.Connection.Send(new RtcSpeaking(1, RtcSignalling.DefaultStreamId, speaker.UserToken));
                }

                if (_dominant != speaker)
                {
                    _dominant = speaker;
                    RtcDominantSpeaker dominant = new(speaker.UserToken);
                    foreach (VoiceParticipant other in _participants)
                    {
                        other.Connection.Send(dominant);
                    }
                }
            }

            foreach (VoiceParticipant listener in _participants)
            {
                if (!speaker.AudibleTo(listener)
                    || listener.Keys is not { } keys || listener.Endpoint is not { } endpoint)
                {
                    continue;
                }

                if (listener.StreamFor(speaker, speech, now, time) is not { } stream)
                {
                    continue;
                }

                (ushort mappedSequence, uint mappedTimestamp) = stream.Map(sequence, timestamp, now, time);
                byte[] rewritten = Media.Rtp.Rewrite(packet, stream.Ssrc, mappedSequence, mappedTimestamp, speaker.AudioSsrc);
                server.SendMedia(keys.Outbound.Protect(rewritten), endpoint);
                speaker.Counters.Forwarded++;
            }
        }
    }

    /// <summary>Ends the speaking state of participants whose speech stopped.</summary>
    internal void Sweep(long now)
    {
        lock (_gate)
        {
            foreach (VoiceParticipant participant in _participants.Where(participant =>
                participant.Speaking && server.Time.GetElapsedTime(participant.LastSpeech, now) > s_speakingHoldTime))
            {
                participant.Speaking = false;
                participant.Connection.Send(new RtcSpeaking(0, RtcSignalling.DefaultStreamId, participant.UserToken));
            }
        }
    }
}
