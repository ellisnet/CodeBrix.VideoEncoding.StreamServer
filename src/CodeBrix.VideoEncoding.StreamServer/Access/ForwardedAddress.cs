using System.Collections.Generic;
using System.Net;
using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Finds the client behind a proxy.</summary>
internal static class ForwardedAddress
{
    /// <summary>
    /// Goes back from the nearest proxy to the first address that is not one of the trusted ones. Everything in front of
    /// that could have been written by the client itself.
    /// </summary>
    public static IPAddress Find(LiveServerRequest request, IReadOnlyList<AddressRange> trusted)
    {
        IPAddress address = request.RemoteEndPoint.Address;
        string[] chain = request.GetHeader("X-Forwarded-For").Split(',');
        for (int i = chain.Length - 1; i >= 0 && IsTrusted(address, trusted); i--)
        {
            if (!IPAddress.TryParse(chain[i].Trim(), out IPAddress before)) break;
            address = before;
        }

        return address;
    }

    private static bool IsTrusted(IPAddress address, IReadOnlyList<AddressRange> trusted)
    {
        foreach (AddressRange range in trusted)
        {
            if (range.Contains(address)) return true;
        }

        return false;
    }
}
