using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>One address, or a network like <c>192.0.2.0/24</c>.</summary>
internal sealed class AddressRange
{
    private readonly byte[] network;
    private readonly int prefixLength;

    private AddressRange(byte[] network, int prefixLength)
    {
        this.network = network;
        this.prefixLength = prefixLength;
    }

    public static bool TryParse(string text, out AddressRange range)
    {
        range = null;
        if (string.IsNullOrEmpty(text)) return false;
        int slash = text.IndexOf('/');
        if (!IPAddress.TryParse(slash < 0 ? text : text.Substring(0, slash), out IPAddress address)) return false;

        // "10.1" is an address to .NET, but surely a mistake in a list of who may come in.
        if (address.AddressFamily == AddressFamily.InterNetwork && text.AsSpan(0, slash < 0 ? text.Length : slash).Count('.') != 3) return false;
        byte[] bytes = address.GetAddressBytes();
        int length = bytes.Length * 8;
        if (slash >= 0 &&
            (!int.TryParse(text.AsSpan(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out length) || length > bytes.Length * 8)) return false;
        range = new AddressRange(bytes, length);
        return true;
    }

    public bool Contains(IPAddress address)
    {
        byte[] bytes = (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).GetAddressBytes();
        if (bytes.Length != network.Length) return false;
        for (int bit = 0; bit < prefixLength; bit += 8)
        {
            int mask = prefixLength - bit >= 8 ? 0xFF : 0xFF << (8 - (prefixLength - bit)) & 0xFF;
            if (((bytes[bit / 8] ^ network[bit / 8]) & mask) != 0) return false;
        }

        return true;
    }
}
