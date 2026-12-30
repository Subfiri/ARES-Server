using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Host.Services.Voice.Media;
using Ares.Structs.Backend.Voice;

namespace Ares.Host.Services.Voice;

/// <summary>
/// Host's voice server for the game's EOS RTC voice chat: signalling on a WebSocket at <see cref="Path"/> on Host's
/// own port, media on one UDP port (ICE-lite, DTLS-SRTP), and forwarding of each participant's Opus audio to the
/// participants of the same room that subscribed to it and did not block it.
/// </summary>
public sealed class VoiceServer : IDisposable
{
    /// <summary>Path of the signalling WebSocket on Host's port.</summary>
    public const string Path = "/ares/v1/voice";

    private const int MaximumMessageBytes = 65536;
    private const int MaximumDatagram = 2048;
    private const int MaximumTracedMessages = 80;
    private const int MaximumLoggedStrayDatagrams = 20;
    private static readonly TimeSpan s_dtlsClientDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_announceFallback = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_sweepInterval = TimeSpan.FromMilliseconds(250);

    private readonly JsonEventLog _log;
    private readonly Lock _roomsGate = new();
    private readonly Dictionary<string, VoiceRoom> _rooms = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, VoiceParticipant> _byFragment = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<IPEndPoint, VoiceParticipant> _byEndpoint = new();
    private readonly ConcurrentDictionary<string, bool> _unknownMessages = new(StringComparer.Ordinal);
    private readonly Socket _socket;
    private readonly ITimer _sweeper;
    private volatile bool _disposed;
    private int _strayDatagrams;

    /// <summary>Opens the UDP media port on <paramref name="bind"/>:<paramref name="port"/>.</summary>
    /// <param name="bind">Local address of the media socket.</param>
    /// <param name="port">UDP media port.</param>
    /// <param name="mediaAddress">The IPv4 address clients send media to.</param>
    /// <param name="clientUrl">Signalling URL handed to clients with their credentials.</param>
    /// <param name="log">Event log.</param>
    /// <param name="time">Clock.</param>
    public VoiceServer(IPAddress bind, int port, IPAddress mediaAddress, string clientUrl, JsonEventLog log, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(bind);
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, IPEndPoint.MaxPort);
        ArgumentNullException.ThrowIfNull(mediaAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientUrl);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(time);
        _log = log;
        Time = time;
        MediaAddress = mediaAddress;
        ClientUrl = clientUrl;
        Tickets = new VoiceTickets(time);
        Certificate = DtlsCertificate.Create(time);
        _socket = new Socket(bind.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        _socket.Bind(new IPEndPoint(bind, port));
        MediaPort = ((IPEndPoint)_socket.LocalEndPoint!).Port;
        Thread receiver = new(Receive) { IsBackground = true, Name = "ARES voice media" };
        receiver.Start();
        _sweeper = time.CreateTimer(_ => Sweep(), null, s_sweepInterval, s_sweepInterval);
        _log.Write("voice_server", new JsonObject
        {
            ["signalling"] = clientUrl,
            ["media"] = $"{mediaAddress}:{MediaPort.ToString(CultureInfo.InvariantCulture)}",
            ["bind"] = bind.ToString(),
        });
    }

    /// <summary>Participant tokens issued with voice credentials.</summary>
    public VoiceTickets Tickets { get; }

    /// <summary>Signalling URL handed to clients.</summary>
    public string ClientUrl { get; }

    /// <summary>The rooms and their participants, for the console.</summary>
    public IReadOnlyList<(string Room, IReadOnlyList<string> Participants)> Rooms
    {
        get
        {
            lock (_roomsGate)
            {
                return [.. _rooms.Values.Select(room => (room.Id, (IReadOnlyList<string>)[.. room.Participants.Select(Describe)]))];
            }
        }
    }

    internal TimeProvider Time { get; }

    internal DtlsCertificate Certificate { get; }

    internal IPAddress MediaAddress { get; }

    internal int MediaPort { get; }

    /// <summary>Serves one accepted signalling WebSocket from <paramref name="remote"/> until the client leaves or disconnects.</summary>
    public async Task ServeAsync(WebSocket socket, string remote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(socket);
        VoiceConnection connection = new(socket);
        Task writer = connection.WriteAsync(cancellationToken);
        VoiceParticipant? participant = null;
        string? user = null;
        long started = Time.GetTimestamp();
        List<string> trace = [];
        try
        {
            byte[] buffer = new byte[8192];
            using MemoryStream message = new();
            while (socket.State == WebSocketState.Open)
            {
                ValueWebSocketReceiveResult result = await socket.ReceiveAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close || message.Length + result.Count > MaximumMessageBytes)
                {
                    break;
                }

                message.Write(buffer, 0, result.Count);
                if (!result.EndOfMessage)
                {
                    continue;
                }

                string text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                message.SetLength(0);
                if (string.IsNullOrWhiteSpace(text))
                {
                    Trace("keepalive");
                    connection.SendText(RtcSignalling.KeepAlive);
                    continue;
                }

                RtcClientMessage? received;
                try
                {
                    received = JsonSerializer.Deserialize<RtcClientMessage>(text);
                }
                catch (JsonException error)
                {
                    _log.Write("voice_bad_message", new JsonObject { ["error"] = error.Message, ["bytes"] = text.Length });
                    continue;
                }

                Trace(received?.Type ?? "null");
                bool keep = received is not null && Handle(received, connection, remote, ref participant);
                user ??= participant?.UserToken;
                if (!keep)
                {
                    break;
                }
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException)
        {
            // The client disconnected.
        }
        finally
        {
            if (participant is not null)
            {
                _ = participant.Room.Leave(participant, "disconnected");
            }

            connection.Close();
            await writer.ConfigureAwait(false);
            _log.Write("voice_session", new JsonObject
            {
                ["user"] = user,
                ["remote"] = remote,
                ["milliseconds"] = (long)Time.GetElapsedTime(started).TotalMilliseconds,
                ["client_close"] = socket.CloseStatus is { } status ? $"{(int)status} {socket.CloseStatusDescription}" : null,
                ["received"] = new JsonArray([.. trace.Select(entry => (JsonNode?)entry)]),
            });
        }

        return;

        void Trace(string what)
        {
            if (trace.Count < MaximumTracedMessages)
            {
                trace.Add($"{what}@{(long)Time.GetElapsedTime(started).TotalMilliseconds}");
            }
        }
    }

    /// <summary>Stops the media socket and drops every participant.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sweeper.Dispose();
        _socket.Dispose();
        List<VoiceRoom> rooms;
        lock (_roomsGate)
        {
            rooms = [.. _rooms.Values];
        }

        foreach (VoiceParticipant participant in rooms.SelectMany(room => room.Participants))
        {
            participant.Connection.Close();
            _ = participant.Room.Leave(participant, "server stopped");
        }
    }

    /// <summary>Called by a room after a participant left: forgets its media session and drops the room once empty.</summary>
    internal void Left(VoiceRoom room, VoiceParticipant participant, string reason)
    {
        _ = _byFragment.TryRemove(participant.IceFragment, out _);
        foreach (KeyValuePair<IPEndPoint, VoiceParticipant> entry in _byEndpoint.Where(entry => entry.Value == participant))
        {
            _ = _byEndpoint.TryRemove(entry);
        }

        participant.CloseMedia();
        lock (_roomsGate)
        {
            if (room.IsEmpty && _rooms.GetValueOrDefault(room.Id) == room)
            {
                _ = _rooms.Remove(room.Id);
            }
        }

        _log.Write("voice_leave", new JsonObject
        {
            ["room"] = room.Id,
            ["user"] = participant.UserToken,
            ["reason"] = reason,
            ["media"] = participant.Keys is not null,
            ["rtp_received"] = participant.Counters.Received,
            ["rtp_rejected"] = participant.Counters.Rejected,
            ["rtcp_received"] = participant.Counters.Rtcp,
            ["rtp_forwarded"] = participant.Counters.Forwarded,
            ["audio_levels"] = new JsonArray([.. participant.Counters.Levels.Select(count => (JsonNode?)count)]),
        });
    }

    /// <summary>Sends one media datagram.</summary>
    internal void SendMedia(byte[] datagram, IPEndPoint endpoint)
    {
        if (_disposed || datagram.Length == 0)
        {
            return;
        }

        try
        {
            _ = _socket.SendTo(datagram, endpoint);
        }
        catch (Exception error) when (error is SocketException or ObjectDisposedException)
        {
            // Lost datagrams are normal for real-time media.
        }
    }

    private static string Describe(VoiceParticipant participant) =>
        $"{participant.UserToken} ({(participant.Keys is not null ? "media" : participant.Endpoint is not null ? "ICE" : "signalling")}"
        + $"{(participant.IsMuted ? ", muted" : "")}{(participant.Speaking ? ", speaking" : "")}, "
        + $"{participant.Counters.Received.ToString(CultureInfo.InvariantCulture)} in / {participant.Counters.Forwarded.ToString(CultureInfo.InvariantCulture)} out)";

    // Signalling: returns false to end the session.
    private bool Handle(RtcClientMessage message, VoiceConnection connection, string remote, ref VoiceParticipant? participant)
    {
        if (message.Type == RtcMessageTypes.Join)
        {
            if (participant is not null)
            {
                return true;
            }

            participant = Join(message, connection, remote);
            return participant is not null;
        }

        if (participant is null)
        {
            return true;
        }

        VoiceRoom room = participant.Room;
        switch (message.Type)
        {
            case RtcMessageTypes.JoinUpdate:
                participant.SignalledFingerprint = message.Fingerprint?.Fingerprint;
                break;
            case RtcMessageTypes.Subscribe when message.SenderToken is { } sender:
                room.Subscribe(participant, sender, message.Audio ?? true);
                break;
            case RtcMessageTypes.Block when message.SenderToken is { } sender:
                room.Block(participant, sender, message.Block ?? true);
                break;
            case RtcMessageTypes.MuteAudio:
                room.Mute(participant, message.IsMuted is not 0, message.ReasonEnum ?? 0);
                break;
            case RtcMessageTypes.Position:
                break;
            case RtcMessageTypes.UserLeft:
                _ = room.Leave(participant, "left");
                participant = null;
                return false;
            default:
                if (_unknownMessages.TryAdd(message.Type ?? "", true))
                {
                    _log.Write("voice_unknown_message", new JsonObject { ["type"] = message.Type });
                }

                break;
        }

        return true;
    }

    private VoiceParticipant? Join(RtcClientMessage message, VoiceConnection connection, string remote)
    {
        if (Tickets.Find(message.Ticket) is not { } ticket)
        {
            _log.Write("voice_join_rejected", new JsonObject { ["remote"] = remote, ["reason"] = "unknown or expired ticket" });
            return null;
        }

        string userToken = string.IsNullOrEmpty(message.UserToken) ? ticket.UserId.ToString(CultureInfo.InvariantCulture) : message.UserToken;
        VoiceRoom? existing;
        lock (_roomsGate)
        {
            existing = _rooms.GetValueOrDefault(ticket.RoomId);
        }

        if (existing?.Find(userToken) is { } earlier)
        {
            earlier.Connection.Close();
            _ = existing.Leave(earlier, "replaced");
        }

        VoiceParticipant participant;
        lock (_roomsGate)
        {
            if (!_rooms.TryGetValue(ticket.RoomId, out VoiceRoom? room))
            {
                room = new VoiceRoom(ticket.RoomId, this);
                _rooms[ticket.RoomId] = room;
            }

            participant = room.Join(connection, userToken);
        }

        _byFragment[participant.IceFragment] = participant;
        _log.Write("voice_join", new JsonObject
        {
            ["room"] = ticket.RoomId,
            ["user"] = userToken,
            ["ticket_user"] = ticket.UserId,
            ["remote"] = remote,
            ["version"] = message.Version,
            ["audio_ssrc"] = participant.AudioSsrc,
        });
        _ = AnnounceLaterAsync(participant);
        return participant;
    }

    // Without media the client would never hear about itself; announce it anyway so signalling problems stay visible.
    private async Task AnnounceLaterAsync(VoiceParticipant participant)
    {
        await Task.Delay(s_announceFallback, Time).ConfigureAwait(false);
        if (participant.Room.Announce(participant))
        {
            _log.Write("voice_media", new JsonObject
            {
                ["room"] = participant.Room.Id,
                ["user"] = participant.UserToken,
                ["result"] = "announced without media",
                ["ice"] = participant.Endpoint?.ToString(),
                ["dtls_started"] = participant.DtlsStarted,
            });
        }
    }

    private void Receive()
    {
        byte[] buffer = new byte[MaximumDatagram];
        EndPoint any = new IPEndPoint(_socket.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
        while (!_disposed)
        {
            int length;
            EndPoint from = any;
            try
            {
                length = _socket.ReceiveFrom(buffer, ref from);
            }
            catch (SocketException)
            {
                // ICMP port unreachable after a client left, and similar: keep serving.
                continue;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            try
            {
                OnDatagram(buffer.AsSpan(0, length), (IPEndPoint)from);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or IndexOutOfRangeException or System.Security.Cryptography.CryptographicException)
            {
                _log.Write("voice_media_error", new JsonObject { ["from"] = from.ToString(), ["error"] = error.Message });
            }
        }
    }

    private void OnDatagram(ReadOnlySpan<byte> packet, IPEndPoint source)
    {
        if (packet.IsEmpty)
        {
            return;
        }

        if (Stun.IsStun(packet))
        {
            OnStun(packet, source);
            return;
        }

        if (!_byEndpoint.TryGetValue(source, out VoiceParticipant? participant))
        {
            LogStray(source, packet, "unknown source");
            return;
        }

        if (packet[0] is >= 20 and <= 63)
        {
            IPEndPoint reply = participant.Endpoint ?? source;
            if (participant.DeliverDtls(packet, Certificate, datagram => SendMedia(datagram, participant.Endpoint ?? reply)) is { } dtls)
            {
                StartHandshake(participant, dtls, asServer: true);
            }

            return;
        }

        if (!Rtp.IsRtpOrRtcp(packet))
        {
            return;
        }

        if (Rtp.IsRtcp(packet))
        {
            participant.Counters.Rtcp++;
            return;
        }

        if (participant.Keys?.Inbound.Unprotect(packet) is not { } plain)
        {
            participant.Counters.Rejected++;
            return;
        }

        if (participant.Counters.Received++ == 0)
        {
            LogFirstRtp(participant, plain);
        }

        participant.Room.Forward(participant, plain, Time.GetTimestamp());
    }

    private void OnStun(ReadOnlySpan<byte> packet, IPEndPoint source)
    {
        if (Stun.ReadBindingRequest(packet) is not { } request || !_byFragment.TryGetValue(request.LocalFragment, out VoiceParticipant? participant))
        {
            LogStray(source, packet, Stun.ReadBindingRequest(packet) is { } unknown ? $"STUN for unknown ufrag {unknown.Username}" : "STUN other than a binding request");
            return;
        }

        SendMedia(Stun.BindingResponse(request, source, participant.IcePassword), source);
        _byEndpoint[source] = participant;
        bool first = participant.Endpoint is null;
        if (!participant.OnIceCheck(source, request.UseCandidate))
        {
            return;
        }

        _log.Write("voice_media", new JsonObject
        {
            ["room"] = participant.Room.Id,
            ["user"] = participant.UserToken,
            ["result"] = request.UseCandidate ? "ICE nominated" : "ICE check",
            ["endpoint"] = source.ToString(),
        });
        if (first)
        {
            _ = StartDtlsClientLaterAsync(participant);
        }
    }

    // The client normally starts DTLS; if it waits for the server instead, take the client role.
    private async Task StartDtlsClientLaterAsync(VoiceParticipant participant)
    {
        await Task.Delay(s_dtlsClientDelay, Time).ConfigureAwait(false);
        if (_disposed || participant.Endpoint is not { } endpoint
            || participant.StartDtlsClient(Certificate, datagram => SendMedia(datagram, participant.Endpoint ?? endpoint)) is not { } dtls)
        {
            return;
        }

        StartHandshake(participant, dtls, asServer: false);
    }

    private void StartHandshake(VoiceParticipant participant, DtlsSrtp dtls, bool asServer)
    {
        Thread thread = new(() =>
        {
            string? failure = participant.RunDtls(dtls, asServer);
            _log.Write("voice_media", new JsonObject
            {
                ["room"] = participant.Room.Id,
                ["user"] = participant.UserToken,
                ["result"] = failure is null ? "DTLS-SRTP ready" : "DTLS failed",
                ["dtls_role"] = asServer ? "server" : "client",
                ["error"] = failure,
                ["fingerprint_matches"] = dtls.PeerFingerprint is null ? null : dtls.PeerFingerprint == participant.SignalledFingerprint,
            });
            if (failure is not null)
            {
                return;
            }

            _ = participant.Room.Announce(participant);
            dtls.Drain();
        })
        {
            IsBackground = true,
            Name = "ARES voice DTLS",
        };
        thread.Start();
    }

    private void LogStray(IPEndPoint source, ReadOnlySpan<byte> packet, string reason)
    {
        if (Interlocked.Increment(ref _strayDatagrams) <= MaximumLoggedStrayDatagrams)
        {
            _log.Write("voice_stray_datagram", new JsonObject
            {
                ["from"] = source.ToString(),
                ["reason"] = reason,
                ["first_byte"] = packet.IsEmpty ? null : packet[0],
                ["bytes"] = packet.Length,
            });
        }
    }

    private void LogFirstRtp(VoiceParticipant participant, byte[] packet)
    {
        int header = Rtp.HeaderLength(packet);
        bool extension = (packet[0] & 0x10) != 0;
        int csrcEnd = 12 + (4 * (packet[0] & 0x0F));
        _log.Write("voice_first_rtp", new JsonObject
        {
            ["room"] = participant.Room.Id,
            ["user"] = participant.UserToken,
            ["ssrc"] = Rtp.Ssrc(packet),
            ["assigned_ssrc"] = participant.AudioSsrc,
            ["payload_type"] = packet[1] & 0x7F,
            ["csrc_count"] = packet[0] & 0x0F,
            ["extension_profile"] = extension ? $"0x{packet[csrcEnd]:X2}{packet[csrcEnd + 1]:X2}" : null,
            ["header_bytes"] = header,
            ["payload_bytes"] = Rtp.PayloadLength(packet),
            ["audio_level"] = Rtp.AudioLevel(packet),
            ["extension_hex"] = extension && header > csrcEnd ? Convert.ToHexString(packet.AsSpan(csrcEnd, header - csrcEnd)) : null,
        });
    }

    private void Sweep()
    {
        List<VoiceRoom> rooms;
        lock (_roomsGate)
        {
            rooms = [.. _rooms.Values];
        }

        long now = Time.GetTimestamp();
        foreach (VoiceRoom room in rooms)
        {
            room.Sweep(now);
        }
    }
}
