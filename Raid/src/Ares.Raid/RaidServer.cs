using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Raid.Transport;
using Ares.Raid.World;

namespace Ares.Raid;

/// <summary>
/// The game socket loop: hands each datagram to the connection layer, sends replies, retries and
/// keepalives. Logs notable connection events at once; <see cref="RaidEventLog"/> and <see cref="TrafficLog"/> log the rest.
/// </summary>
/// <param name="socket">Bound UDP socket.</param>
/// <param name="connections">The connection layer (used by this loop only).</param>
/// <param name="log">Event log.</param>
/// <param name="clock">Monotonic clock in seconds.</param>
/// <param name="admin">Admin commands, run between packets; null for none.</param>
/// <param name="currentRaid">The raid being served, if any; null to log no raid-level events.</param>
/// <param name="profile">The section times the connection layer and the world add; the traffic summary reports and clears them.</param>
public sealed class RaidServer(Socket socket, RaidConnections connections, JsonEventLog log, Func<double> clock, RaidAdmin? admin = null, Func<RaidWorld?>? currentRaid = null,
    LoopProfile? profile = null)
{
    private const int MaxDatagramBytes = 65536;

    private static readonly HashSet<ConnectionEvent> s_routine =
    [
        ConnectionEvent.Acknowledged,
        ConnectionEvent.ReplySent,
        ConnectionEvent.KeepaliveSent,
        ConnectionEvent.DirectStreamReceived,
        ConnectionEvent.DirectStreamDropped,
        ConnectionEvent.ReplayedPacket,

        // A client keeps sending after its connection was dropped; the traffic summary counts these.
        ConnectionEvent.PacketBeforeHandshake,
    ];

    private readonly RaidEventLog _events = new(log, currentRaid ?? (() => null));
    private readonly TrafficLog _traffic = new(log, connections, clock, currentRaid ?? (() => null), profile);

    // Why a packet could not be sent in this pass of the loop, if one could not.
    private SocketError? _sendError;

    /// <summary>Serves until <paramref name="stop"/> is cancelled.</summary>
    /// <param name="stop">Stops the loop.</param>
    public void Run(CancellationToken stop)
    {
        byte[] buffer = new byte[MaxDatagramBytes];

        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (socket.Poll(WaitMicroseconds(), SelectMode.SelectRead))
                {
                    long received = Stopwatch.GetTimestamp();
                    EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    int length = socket.ReceiveFrom(buffer, ref remote);
                    ConnectionResult result = connections.Handle(buffer[..length], (IPEndPoint)remote);
                    Send(result, remote);
                    _traffic.Receive.Add(received);
                }

                long serviced = Stopwatch.GetTimestamp();
                foreach ((IPEndPoint peer, ConnectionResult result) in connections.Poll())
                {
                    Send(result, peer);
                }

                _traffic.Service.Add(serviced);
                long administered = Stopwatch.GetTimestamp();
                admin?.RunPending();
                _traffic.Admin.Add(administered);
                _events.Report();
                _traffic.Report();
                if (_sendError is not { } failed)
                {
                    continue;
                }

                _sendError = null;
                log.Write("socket_error", failed.ToString());
            }
            catch (SocketException error)
            {
                // A peer that went away (an unreachable-port report) must not stop the server.
                log.Write("socket_error", error.SocketErrorCode.ToString());
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                log.Write(new JsonObject { ["unexpected_error"] = error.GetType().Name, ["message"] = error.Message });
            }
        }

        foreach ((IPEndPoint peer, ConnectionResult result) in connections.DisconnectAll("Server is shutting down"))
        {
            Send(result, peer);
        }
    }

    // Without client traffic the loop wakes for the rest of a burst and for the next server tick (every 50 ms without ticks).
    private int WaitMicroseconds()
    {
        bool ticks = connections.ServiceInterval > 0;
        if (connections.NextPollAt is not { } next)
        {
            return ticks ? 1000 : 50_000;
        }

        return (int)Math.Clamp((next - clock()) * 1_000_000, 1000, ticks ? connections.ServiceInterval * 1_000_000 : 50_000);
    }

    private void Send(ConnectionResult result, EndPoint peer)
    {
        if (result.Reply is { } reply)
        {
            try
            {
                socket.SendTo(reply, peer);
            }
            catch (SocketException error)
            {
                // The other players' packets still go out.
                _sendError = error.SocketErrorCode;
            }
        }

        _traffic.Count(result.Event);
        if (!s_routine.Contains(result.Event))
        {
            log.Write(new JsonObject { ["raid_event"] = result.Event.ToString(), ["detail"] = result.Detail });
        }
    }
}
