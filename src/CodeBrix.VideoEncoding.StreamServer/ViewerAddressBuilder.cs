using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using CodeBrix.VideoEncoding.StreamServer.Settings;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Writes down the addresses at which a stream can be watched.</summary>
internal static class ViewerAddressBuilder
{
    /// <param name="options">The settings.</param>
    /// <param name="ports">The open ports.</param>
    /// <param name="path">The path.</param>
    /// <param name="host">The name by which the server was reached; used unless the settings name another.</param>
    /// <param name="userName">The user name that viewers need, or null.</param>
    /// <returns>The addresses, the best first. The password is written as <c>{password}</c>.</returns>
    public static List<string> Build(StreamServerOptions options, IEnumerable<RunningListener> ports, string path, string host, string userName)
    {
        if (!string.IsNullOrEmpty(options.PublicHost)) host = options.PublicHost;
        string login = userName == null ? string.Empty : Uri.EscapeDataString(userName) + ":{password}@";
        List<string> addresses = new List<string>();
        if (!string.IsNullOrEmpty(options.PublicHttpAddress))
        {
            string address = options.PublicHttpAddress.Replace("{host}", host, StringComparison.Ordinal).Replace("{path}", path, StringComparison.Ordinal);
            int scheme = address.IndexOf("://", StringComparison.Ordinal);
            addresses.Add(scheme < 0 ? address : address.Insert(scheme + 3, login));
        }

        if (!string.IsNullOrEmpty(host))
        {
            Dictionary<ListenerKind, string> own = new Dictionary<ListenerKind, string>();
            foreach (RunningListener port in ports)
            {
                IPEndPoint endPoint = port.EndPoint;
                if (endPoint == null || port.Settings.Kind == ListenerKind.Api) continue;

                // A port that is open on this computer only is meant for a program in front of it.
                if (IPAddress.IsLoopback(endPoint.Address) && !IsThisComputer(host)) continue;
                (string scheme, int usual) = port.Settings.Kind switch
                {
                    ListenerKind.Rtsp => ("rtsp", 554),
                    ListenerKind.Rtsps => ("rtsps", 322),
                    _ => port.Settings.Options.Certificate == null ? ("http", 80) : ("https", 443)
                };
                string number = endPoint.Port == usual ? string.Empty : ":" + endPoint.Port.ToString(CultureInfo.InvariantCulture);
                own[port.Settings.Kind] = $"{scheme}://{login}{host}{number}/{path}";
            }

            foreach (ListenerKind kind in new[] { ListenerKind.Webm, ListenerKind.Rtsps, ListenerKind.Rtsp })
            {
                if (own.TryGetValue(kind, out string address)) addresses.Add(address);
            }

            // Encrypted ones first; sorting must not change the order otherwise.
            List<string> plain = addresses.FindAll(address => !IsEncrypted(address));
            addresses.RemoveAll(address => !IsEncrypted(address));

            // A password belongs on an open road only when there is no other.
            if (userName == null || addresses.Count == 0) addresses.AddRange(plain);
        }

        return addresses.FindAll(IsPlainText);
    }

    private static bool IsEncrypted(string address) =>
        address.StartsWith("https:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("rtsps:", StringComparison.OrdinalIgnoreCase);

    private static bool IsThisComputer(string host) =>
        host == "localhost" || (IPAddress.TryParse(host.Trim('[', ']'), out IPAddress address) && IPAddress.IsLoopback(address));

    private static bool IsPlainText(string address)
    {
        foreach (char c in address)
        {
            if (c <= ' ' || c > '~') return false;
        }

        return true;
    }
}
