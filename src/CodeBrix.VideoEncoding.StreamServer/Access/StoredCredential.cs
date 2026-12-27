using System;
using System.Security.Cryptography;
using System.Text;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>A user name or password as it stands in the settings: plain, or as a hash.</summary>
internal sealed class StoredCredential
{
    private const string Sha256Prefix = "sha256:";

    private readonly byte[] hash;

    private StoredCredential(string plain, byte[] hash)
    {
        Plain = plain;
        this.hash = hash;
    }

    /// <summary>The text itself, or null when only its hash is known.</summary>
    public string Plain { get; }

    public bool IsHashed => Plain == null;

    /// <exception cref="FormatException">It says it is a hash, but is not a usable one.</exception>
    public static StoredCredential Parse(string text)
    {
        if (text.StartsWith("argon2:", StringComparison.Ordinal))
            throw new FormatException("Argon2 hashes cannot be checked here. Use a sha256: hash, or a login service.");
        if (!text.StartsWith(Sha256Prefix, StringComparison.Ordinal)) return new StoredCredential(text, SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        byte[] hash = new byte[SHA256.HashSizeInBytes + 4];
        if (!Convert.TryFromBase64String(text.Substring(Sha256Prefix.Length), hash, out int length) || length != SHA256.HashSizeInBytes)
            throw new FormatException("The text after \"sha256:\" is not a SHA-256 hash in Base64.");
        return new StoredCredential(null, hash.AsSpan(0, length).ToArray());
    }

    public static string Hash(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        return Sha256Prefix + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>Compares in a time that does not tell how much was right.</summary>
    public bool Matches(string guess) =>
        CryptographicOperations.FixedTimeEquals(hash, SHA256.HashData(Encoding.UTF8.GetBytes(guess ?? string.Empty)));
}
