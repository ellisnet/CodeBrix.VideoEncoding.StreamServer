using System;
using System.Net;
using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Somebody wants to do something: who, what, where, and with which login.</summary>
internal sealed class AccessQuestion
{
    public AccessQuestion(StreamServerAction action, string path, LiveServerRequest request, IPAddress address, string protocol, bool allowTokenInQuery)
    {
        Action = action;
        Path = path;
        Request = request;
        Address = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        Protocol = protocol;
        UserName = request.UserName;
        Password = request.Password;
        Token = request.BearerToken;

        // "Bearer name:password" is another way to write a login.
        int colon = Token == null ? -1 : Token.IndexOf(':');
        if (colon >= 0)
        {
            UserName = Token.Substring(0, colon);
            Password = Token.Substring(colon + 1);
            Token = null;
        }

        // Players have no field for a token, but they have one for a password.
        if (string.IsNullOrEmpty(Token)) Token = LooksLikeToken(Password) ? Password : null;
        if (Token == null && allowTokenInQuery)
        {
            string found = request.GetQueryValue("token");
            if (string.IsNullOrEmpty(found)) found = request.GetQueryValue("jwt");
            Token = string.IsNullOrEmpty(found) ? null : found;
        }
    }

    public StreamServerAction Action { get; }

    public string Path { get; }

    public LiveServerRequest Request { get; }

    public IPAddress Address { get; }

    /// <summary><c>rtsp</c>, <c>webm</c> or <c>api</c>.</summary>
    public string Protocol { get; }

    public string UserName { get; }

    public string Password { get; }

    public string Token { get; }

    /// <summary>Whether something was given that could have been right.</summary>
    public bool HasLogin => UserName != null || Token != null;

    /// <summary>Set for a stream whose publisher wants a login: rules for everybody do not count there.</summary>
    public bool IgnoreAnyone { get; set; }

    // Three parts of Base64 separated by full stops.
    private static bool LooksLikeToken(string text) => text != null && text.StartsWith("ey", StringComparison.Ordinal) && text.AsSpan().Count('.') == 2;
}
