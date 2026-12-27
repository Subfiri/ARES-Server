using System.Globalization;
using System.Net;

namespace Ares.Host.Services.SharedLogs;

/// <summary>An address in a log.</summary>
/// <param name="Scheme">What stands before the host, such as <c>http://</c>, or nothing.</param>
/// <param name="Host">The host's name or IP address.</param>
/// <param name="Port">The port; null without one.</param>
internal sealed record SharedLogAddress(string Scheme, string Host, int? Port)
{
    /// <summary>Whether the host is an IP address and no name.</summary>
    internal bool IsNumeric => IPAddress.TryParse(Host, out _);

    /// <summary>The address <paramref name="text"/> is, or null: a URL, or a host with or without a port.</summary>
    internal static SharedLogAddress? TryParse(string text)
    {
        if (text.Contains("://", StringComparison.Ordinal))
        {
            return Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) && uri.Host.Length > 0
                ? new SharedLogAddress($"{uri.Scheme}://", uri.Host.Trim('[', ']'), uri.IsDefaultPort || uri.Port < 0 ? null : uri.Port)
                : null;
        }

        // An IPv6 address holds colons itself: a port follows it only outside of its brackets.
        int colon = text.LastIndexOf(':');
        bool hasPort = colon > 0 && (text[colon - 1] == ']' || text.IndexOf(':', StringComparison.Ordinal) == colon);
        string host = (hasPort ? text[..colon] : text).Trim('[', ']');
        int? port = hasPort && int.TryParse(text.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : null;
        return host.Length > 0 ? new SharedLogAddress("", host, port) : null;
    }
}
