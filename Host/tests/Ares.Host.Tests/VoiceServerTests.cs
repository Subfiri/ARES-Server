using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Ares.Common.Logging;
using Ares.Host.Services.Voice;
using Ares.Host.Services.Voice.Media;

namespace Ares.Host.Tests;

public sealed class VoiceServerTests
{
    private const string Room = "proximity-vc-test";

    [Fact]
    public async Task Two_participants_join_set_up_media_in_both_DTLS_roles_and_hear_each_other_and_themselves_when_subscribed_unless_blocked()
    {
        await using LiveOutput output = new();
        using VoiceServer server = new(IPAddress.Loopback, 0, IPAddress.Loopback, "ws://test/", new JsonEventLog(output), TimeProvider.System);
        await using VoiceTestClient first = await VoiceTestClient.ConnectAsync(server);
        await using VoiceTestClient second = await VoiceTestClient.ConnectAsync(server);

        JsonElement firstJoin = await first.JoinAsync(server.Tickets.Issue(Room, 1), "1");
        Assert.Equal("1", firstJoin.GetProperty("user_token").GetString());
        Assert.Equal(10u, first.AudioSsrc);
        Assert.Equal([20u, 30u, 40u, 50u, 60u], first.ReservedSsrcs);
        Assert.Equal(0, firstJoin.GetProperty("users").GetArrayLength());
        first.ConnectIce();
        SrtpKeys firstKeys = await first.HandshakeAsync(asServer: false);
        _ = await first.WaitForAsync("user_joined", message => message.GetProperty("user_token").GetString() == "1");
        _ = await first.WaitForAsync("network_status");

        JsonElement secondJoin = await second.JoinAsync(server.Tickets.Issue(Room, 2), "2");
        Assert.Equal(70u, second.AudioSsrc);
        string listed = Assert.Single(secondJoin.GetProperty("users").EnumerateArray()).GetString()!;
        Assert.Equal("1", JsonDocument.Parse(listed).RootElement.GetProperty("user_token").GetString());
        second.ConnectIce();
        SrtpKeys secondKeys = await second.HandshakeAsync(asServer: true);
        _ = await second.WaitForAsync("user_joined", message => message.GetProperty("user_token").GetString() == "2");
        _ = await first.WaitForAsync("user_joined", message => message.GetProperty("user_token").GetString() == "2");

        await second.SendAsync(new { type = "subscribe", sender_token = "1", audio = true, data = false, video = false, message_id = 0 });
        _ = await second.WaitForAsync("audio_only", message => message.GetProperty("user_token").GetString() == "1");
        await first.SendAsync(new { type = "mute_audio", is_muted = 0, user_token = "1", reason_enum = 0 });
        JsonElement mute = await second.WaitForAsync("mute_audio");
        Assert.False(mute.GetProperty("is_muted").GetBoolean());

        byte[] speech = [.. Enumerable.Range(0, 120).Select(value => (byte)value)];
        first.SendMedia(firstKeys.Outbound.Protect(VoiceMediaTests.RtpPacket(first.AudioSsrc, 1000, speech)));
        byte[] heard = secondKeys.Inbound.Unprotect(second.ReceiveMedia(Waiting.Limit) ?? throw new TimeoutException("no media"))
            ?? throw new InvalidOperationException("forwarded packet did not authenticate");
        Assert.Equal(second.ReservedSsrcs[0], Rtp.Ssrc(heard));
        Assert.Equal(first.AudioSsrc, BinaryPrimitives.ReadUInt32BigEndian(heard.AsSpan(12)));
        Assert.Equal(speech, heard[16..]);
        Assert.Equal(1, (await first.WaitForAsync("speaking")).GetProperty("is_speaking").GetInt32());
        Assert.Equal("1", (await second.WaitForAsync("dominant_speaker")).GetProperty("user_token").GetString());

        // The next packet continues the reserved stream's numbering.
        first.SendMedia(firstKeys.Outbound.Protect(VoiceMediaTests.RtpPacket(first.AudioSsrc, 1001, speech, timestamp: 1920)));
        byte[] next = secondKeys.Inbound.Unprotect(second.ReceiveMedia(Waiting.Limit)!)!;
        Assert.Equal((ushort)(Rtp.Sequence(heard) + 1), Rtp.Sequence(next));
        Assert.Equal(Rtp.Timestamp(heard) + 960, Rtp.Timestamp(next));

        await second.SendAsync(new { type = "block", sender_token = "1", block = true });
        await second.SendTextAsync(" ");

        // The server reads the messages in order and answers this one, so the block counts by then.
        await second.SendAsync(new { type = "subscribe", sender_token = "2", audio = true, data = false, video = false, message_id = 0 });
        _ = await second.WaitForAsync("audio_only", message => message.GetProperty("user_token").GetString() == "2");
        first.SendMedia(firstKeys.Outbound.Protect(VoiceMediaTests.RtpPacket(first.AudioSsrc, 1002, speech)));
        Assert.Null(second.ReceiveMedia(TimeSpan.FromMilliseconds(400)));

        Assert.Null(first.ReceiveMedia(TimeSpan.FromMilliseconds(50)));

        // A participant that subscribes to itself gets its own audio back, credited to itself.
        await first.SendAsync(new { type = "subscribe", sender_token = "1", audio = true, data = false, video = false, message_id = 0 });
        _ = await first.WaitForAsync("audio_only", message => message.GetProperty("user_token").GetString() == "1");
        first.SendMedia(firstKeys.Outbound.Protect(VoiceMediaTests.RtpPacket(first.AudioSsrc, 1003, speech)));
        byte[] echo = firstKeys.Inbound.Unprotect(first.ReceiveMedia(Waiting.Limit) ?? throw new TimeoutException("no echo"))!;
        Assert.Equal(first.ReservedSsrcs[0], Rtp.Ssrc(echo));
        Assert.Equal(first.AudioSsrc, BinaryPrimitives.ReadUInt32BigEndian(echo.AsSpan(12)));

        await second.SendAsync(new { type = "user_left", user_token = "2" });
        _ = await first.WaitForAsync("user_left", message => message.GetProperty("user_token").GetString() == "2");
        Assert.Contains("\"DTLS-SRTP ready\"", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_join_with_an_unknown_ticket_is_closed_without_an_answer()
    {
        await using LiveOutput output = new();
        using VoiceServer server = new(IPAddress.Loopback, 0, IPAddress.Loopback, "ws://test/", new JsonEventLog(output), TimeProvider.System);
        await using VoiceTestClient client = await VoiceTestClient.ConnectAsync(server);

        await client.SendJoinAsync("not-issued", "1");
        await client.Closed.WaitAsync(Waiting.Limit, TestContext.Current.CancellationToken);
        Assert.Contains("voice_join_rejected", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_datagram_is_ignored()
    {
        await using LiveOutput output = new();
        using VoiceServer server = new(IPAddress.Loopback, 0, IPAddress.Loopback, "ws://test/", new JsonEventLog(output), TimeProvider.System);
        using UdpClient client = new(new IPEndPoint(IPAddress.Loopback, 0));
        IPEndPoint media = new(IPAddress.Loopback, server.MediaPort);

        await client.SendAsync(Array.Empty<byte>(), media, TestContext.Current.CancellationToken);
        await client.SendAsync(new byte[] { 0xFF }, media, TestContext.Current.CancellationToken);
        await Waiting.Until(() => output.ToString().Contains("voice_stray_datagram", StringComparison.Ordinal));

        Assert.DoesNotContain("voice_media_error", output.ToString(), StringComparison.Ordinal);
    }

    // What the server logs, readable while its threads still write.
    private sealed class LiveOutput : StringWriter
    {
        private readonly Lock _lock = new();

        public override void WriteLine(string? value)
        {
            lock (_lock)
            {
                base.WriteLine(value);
            }
        }

        public override string ToString()
        {
            lock (_lock)
            {
                return base.ToString();
            }
        }
    }
}
