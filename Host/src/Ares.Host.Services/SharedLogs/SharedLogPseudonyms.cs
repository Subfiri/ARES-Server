using System.Globalization;
using System.Net;

namespace Ares.Host.Services.SharedLogs;

/// <summary>
/// The made-up names of one shared log, such as <c>player-3</c>: numbered as they first appear, and the same for the same
/// player, address or id through the whole file.
/// </summary>
internal sealed class SharedLogPseudonyms
{
    private readonly Dictionary<string, string> _given = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    // A name or id of a player, to another one of the same player.
    private readonly Dictionary<string, string> _samePlayer = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many players have a made-up name.</summary>
    internal int Players => _counts.GetValueOrDefault("player");

    /// <summary>How many addresses have a made-up name.</summary>
    internal int Addresses => _counts.GetValueOrDefault("address");

    /// <summary>Notes that two names or ids are the same player's.</summary>
    internal void SamePlayer(string one, string other)
    {
        (string first, string second) = (First(one), First(other));
        if (!first.Equals(second, StringComparison.OrdinalIgnoreCase))
        {
            _samePlayer[second] = first;
        }
    }

    /// <summary>The made-up name of the player with this name or id.</summary>
    internal string Player(string nameOrId) => Of("player", First(nameOrId));

    /// <summary>The made-up name of a raid, party, room or anything else with an id of its own.</summary>
    internal string Id(string id) => Of("id", id.Replace("-", "", StringComparison.Ordinal));

    /// <summary>The made-up name of a port.</summary>
    internal string Port(int port) => Of("port", port.ToString(CultureInfo.InvariantCulture));

    /// <summary>The made-up name of a host and its port. An address that means this computer or any address stays.</summary>
    internal string Address(string host, int? port)
    {
        string shown = host;
        if (IPAddress.TryParse(host, out IPAddress? address))
        {
            address = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
            bool says = !IPAddress.IsLoopback(address) && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.IPv6Any);
            shown = says ? Of("address", address.ToString()) : address.ToString();
        }
        else if (!host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            shown = Of("address", host);
        }

        return port is { } number ? $"{shown}:{Port(number)}" : shown;
    }

    private string First(string nameOrId)
    {
        string first = nameOrId;
        while (_samePlayer.TryGetValue(first, out string? earlier))
        {
            first = earlier;
        }

        return first;
    }

    private string Of(string kind, string real)
    {
        string key = $"{kind} {real}";
        if (_given.TryGetValue(key, out string? given))
        {
            return given;
        }

        int number = _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
        return _given[key] = string.Create(CultureInfo.InvariantCulture, $"{kind}-{number}");
    }
}
