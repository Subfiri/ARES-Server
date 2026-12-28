using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ares.Host.Services.Voice;
using Ares.Host.Services.Voice.Media;

namespace Ares.Host.Tests;

/// <summary>
/// A voice client for tests: signalling over a WebSocket served by <see cref="VoiceServer.ServeAsync"/> (no HTTP upgrade),
/// and media over a real loopback UDP socket with ICE checks, DTLS-SRTP and SRTP.
/// </summary>
internal sealed class VoiceTestClient : IAsyncDisposable
{
    private static readonly string[] s_joinOptions = ["subscribe", "dtx", "speaking_self_only", "ras_csrc", "reserved_audio_streams"];

    private readonly TcpClient _tcp;
    private readonly TcpClient _serverTcp;
    private readonly WebSocket _socket;
    private readonly Task _serve;
    private readonly List<JsonElement> _messages = [];
    private readonly SemaphoreSlim _arrived = new(0);
    private readonly Socket _udp = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly BlockingCollection<byte[]> _stun = [];
    private readonly BlockingCollection<byte[]> _media = [];
    private readonly CancellationTokenSource _stop = new();
    private DtlsSrtp? _dtls;
    private IPEndPoint? _server;

    private VoiceTestClient(TcpClient tcp, TcpClient serverTcp, WebSocket socket, Task serve)
    {
        _tcp = tcp;
        _serverTcp = serverTcp;
        _socket = socket;
        _serve = serve;
        Closed = ReadAsync();
        _udp.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        Thread udpReader = new(ReadUdp) { IsBackground = true };
        udpReader.Start();
    }

    private JsonElement JoinResponse { get; set; }

    /// <summary>The reserved stream SSRCs from <see cref="JoinResponse"/>.</summary>
    public uint[] ReservedSsrcs => [.. JoinResponse.GetProperty("reserved_audio_streams").EnumerateArray().Select(stream => stream.GetProperty("ssrc").GetUInt32())];

    public uint AudioSsrc => JoinResponse.GetProperty("ssrc").GetProperty("audio").GetUInt32();

    public static async Task<VoiceTestClient> ConnectAsync(VoiceServer server)
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        TcpClient tcp = new();
        await tcp.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        TcpClient serverTcp = await listener.AcceptTcpClientAsync();
        WebSocket serverSocket = WebSocket.CreateFromStream(serverTcp.GetStream(), new WebSocketCreationOptions { IsServer = true });
        WebSocket clientSocket = WebSocket.CreateFromStream(tcp.GetStream(), new WebSocketCreationOptions { IsServer = false });
        return new VoiceTestClient(tcp, serverTcp, clientSocket, server.ServeAsync(serverSocket, "test", CancellationToken.None));
    }

    public Task SendAsync(object message) => SendTextAsync(JsonSerializer.Serialize(message));

    public async Task SendTextAsync(string text) =>
        await _socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);

    /// <summary>Completes when the server closed the signalling connection.</summary>
    public Task Closed { get; }

    /// <summary>Sends <c>join</c> and waits for <c>join_res</c>.</summary>
    public async Task<JsonElement> JoinAsync(string ticket, string userToken)
    {
        await SendJoinAsync(ticket, userToken);
        JoinResponse = await WaitForAsync("join_res");
        await SendAsync(new { type = "join_update", fingerprint = new { fingerprint = "sha-256 00" } });
        return JoinResponse;
    }

    public Task SendJoinAsync(string ticket, string userToken) =>
        SendAsync(new Dictionary<string, object>
        {
            ["type"] = "join",
            ["ticket"] = ticket,
            ["user_token"] = userToken,
            ["options"] = s_joinOptions,
            ["version"] = "test",
            ["connection_id"] = "0123456789ABCDEF0123456789ABCDEF",
        });

    /// <summary>Waits for the next message of <paramref name="type"/> matching <paramref name="match"/>; earlier other messages stay queued.</summary>
    public async Task<JsonElement> WaitForAsync(string type, Func<JsonElement, bool>? match = null)
    {
        using CancellationTokenSource timeout = new(Waiting.Limit);
        while (true)
        {
            lock (_messages)
            {
                int index = _messages.FindIndex(message => message.GetProperty("type").GetString() == type && (match?.Invoke(message) ?? true));
                if (index >= 0)
                {
                    JsonElement found = _messages[index];
                    _messages.RemoveAt(index);
                    return found;
                }
            }

            try
            {
                await _arrived.WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                lock (_messages)
                {
                    throw new TimeoutException($"No {type}; received: {string.Join(", ", _messages.Select(message => message.GetProperty("type").GetString()))}");
                }
            }
        }
    }

    /// <summary>Sends a nominating ICE check to the server's media port and checks the signed answer.</summary>
    public void ConnectIce()
    {
        JsonElement ice = JoinResponse.GetProperty("ice");
        _server = new IPEndPoint(IPAddress.Parse(JoinResponse.GetProperty("ipv4").GetString()!), JoinResponse.GetProperty("udp_port").GetInt32());
        _dtls = new DtlsSrtp(DtlsCertificate.Create(TimeProvider.System), datagram => _udp.SendTo(datagram, _server));
        _ = _udp.SendTo(BindingRequest($"{ice.GetProperty("ufrag").GetString()}:client", useCandidate: true), _server);
        Assert.True(_stun.TryTake(out byte[]? response, Waiting.Limit), "no STUN answer");
        Assert.True(IntegrityMatches(response, ice.GetProperty("pwd").GetString()!));
        Assert.Equal(_udp.LocalEndPoint, MappedAddress(response));
    }

    /// <summary>Runs DTLS (this client as server when <paramref name="asServer"/>) and returns the SRTP keys.</summary>
    public Task<SrtpKeys> HandshakeAsync(bool asServer) => Task.Factory.StartNew(() => _dtls!.Handshake(asServer), TaskCreationOptions.LongRunning);

    public void SendMedia(byte[] datagram) => _udp.SendTo(datagram, _server!);

    /// <summary>The next SRTP/SRTCP datagram from the server, or null after <paramref name="wait"/>.</summary>
    public byte[]? ReceiveMedia(TimeSpan wait) => _media.TryTake(out byte[]? datagram, wait) ? datagram : null;

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _dtls?.Dispose();
        _udp.Dispose();
        _socket.Abort();
        _tcp.Dispose();
        _serverTcp.Dispose();
        await Task.WhenAny(_serve, Task.Delay(Waiting.Limit));
        await Task.WhenAny(Closed, Task.Delay(Waiting.Limit));
        _socket.Dispose();
        _stop.Dispose();
        _arrived.Dispose();
    }

    internal static byte[] BindingRequest(string username, bool useCandidate)
    {
        byte[] name = Encoding.UTF8.GetBytes(username);
        int padded = (name.Length + 3) & ~3;
        byte[] message = new byte[20 + 4 + padded + (useCandidate ? 4 : 0)];
        BinaryPrimitives.WriteUInt16BigEndian(message, 0x0001);
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), (ushort)(message.Length - 20));
        BinaryPrimitives.WriteUInt32BigEndian(message.AsSpan(4), 0x2112A442);
        RandomNumberGenerator.Fill(message.AsSpan(8, 12));
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(20), 0x0006);
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(22), (ushort)name.Length);
        name.CopyTo(message, 24);
        if (useCandidate)
        {
            BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(24 + padded), 0x0025);
        }

        return message;
    }

    // Finds MESSAGE-INTEGRITY and checks it over the message before it, with the length field covering it.
    internal static bool IntegrityMatches(byte[] message, string password)
    {
        for (int offset = 20; offset + 4 <= message.Length;)
        {
            int type = BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(offset));
            int length = BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(offset + 2));
            if (type == 0x0008)
            {
                byte[] signed = message[..offset];
                BinaryPrimitives.WriteUInt16BigEndian(signed.AsSpan(2), (ushort)(offset + 24 - 20));
                return HMACSHA1.HashData(Encoding.UTF8.GetBytes(password), signed).AsSpan().SequenceEqual(message.AsSpan(offset + 4, 20));
            }

            offset += 4 + ((length + 3) & ~3);
        }

        return false;
    }

    internal static IPEndPoint MappedAddress(byte[] message)
    {
        Assert.Equal(0x0020, BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(20)));
        int port = BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(26)) ^ 0x2112;
        byte[] address = [.. message.AsSpan(28, 4).ToArray().Select((value, index) => (byte)(value ^ message[4 + index]))];
        return new IPEndPoint(new IPAddress(address), port);
    }

    private async Task ReadAsync()
    {
        byte[] buffer = new byte[65536];
        try
        {
            while (_socket.State == WebSocketState.Open)
            {
                WebSocketReceiveResult result = await _socket.ReceiveAsync(buffer, _stop.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                string text = Encoding.UTF8.GetString(buffer, 0, result.Count);
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                lock (_messages)
                {
                    _messages.Add(JsonDocument.Parse(text).RootElement.Clone());
                }

                _ = _arrived.Release();
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            // Closed.
        }
    }

    private void ReadUdp()
    {
        byte[] buffer = new byte[2048];
        while (true)
        {
            int length;
            try
            {
                length = _udp.Receive(buffer);
            }
            catch (Exception error) when (error is SocketException or ObjectDisposedException)
            {
                return;
            }

            byte[] datagram = buffer[..length];
            switch (datagram[0])
            {
                case < 4:
                    _stun.Add(datagram);
                    break;
                case >= 20 and <= 63:
                    _dtls?.Deliver(datagram);
                    break;
                default:
                    _media.Add(datagram);
                    break;
            }
        }
    }
}
