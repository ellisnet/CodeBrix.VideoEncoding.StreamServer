using System.Security.Cryptography;
using System.Text;
using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Who may watch one stream, as its publisher wished.</summary>
internal sealed class AccessGrant
{
    private readonly byte[] key;
    private readonly byte[] name;
    private readonly byte[] password;

    public AccessGrant(ViewerAccess access)
    {
        IsAnonymous = access.IsAnonymous;
        if (IsAnonymous) return;

        // Nothing here needs the password itself again, so it is not kept.
        key = RandomNumberGenerator.GetBytes(32);
        name = Digest(access.UserName);
        password = Digest(access.Password);
        UserName = access.UserName;
    }

    public bool IsAnonymous { get; }

    public string UserName { get; }

    public bool Allows(string userName, string givenPassword)
    {
        if (IsAnonymous) return true;
        if (userName == null || givenPassword == null) return false;
        return CryptographicOperations.FixedTimeEquals(name, Digest(userName)) & CryptographicOperations.FixedTimeEquals(password, Digest(givenPassword));
    }

    private byte[] Digest(string text) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(text));
}
