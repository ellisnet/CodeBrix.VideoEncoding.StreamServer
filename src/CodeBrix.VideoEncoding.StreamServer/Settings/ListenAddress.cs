using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>Reads addresses like <c>:8554</c> and <c>127.0.0.1:8554</c>.</summary>
internal static class ListenAddress
{
    public static bool TryParse(string text, out IPEndPoint endPoint)
    {
        endPoint = null;
        int colon = text == null ? -1 : text.LastIndexOf(':');
        if (colon < 0 || !int.TryParse(text.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port > 65535) return false;
        string host = text.Substring(0, colon);
        if (host.Length == 0)
        {
            endPoint = new IPEndPoint(Everywhere, port);
            return true;
        }

        if (host == "localhost") host = "127.0.0.1";
        bool isBracketed = host.StartsWith('[') && host.EndsWith(']');
        if (!IPAddress.TryParse(isBracketed ? host[1..^1] : host, out IPAddress address)) return false;
        if (address.AddressFamily == AddressFamily.InterNetworkV6 != isBracketed) return false;
        endPoint = new IPEndPoint(address, port);
        return true;
    }

    /// <summary>Every network of this computer, with IPv4 and, where there is one, IPv6.</summary>
    public static IPAddress Everywhere => Socket.OSSupportsIPv6 ? IPAddress.IPv6Any : IPAddress.Any;
}
