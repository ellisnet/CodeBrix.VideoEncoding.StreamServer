using System;
using System.Collections.Generic;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>One user of <see cref="StreamServerAuthMethod.Internal" />.</summary>
public sealed class StreamServerUser
{
    /// <summary>
    /// The user name, or <c>any</c> for everybody, with or without a login. Instead of the plain name,
    /// <see cref="HashPassword" />'s result works too.
    /// </summary>
    public string User { get; set; }

    /// <summary>
    /// The password: plain, or better <see cref="HashPassword" />'s result. Not looked at for <c>any</c>. Null or empty
    /// accepts every password.
    /// </summary>
    public string Pass { get; set; }

    /// <summary>The addresses (<c>192.0.2.7</c>) and networks (<c>192.0.2.0/24</c>) this user may come from. Empty: any.</summary>
    public IList<string> Ips { get; } = new List<string>();

    /// <summary>What the user may do. Empty: nothing.</summary>
    public IList<StreamPermission> Permissions { get; } = new List<StreamPermission>();

    /// <summary>
    /// Turns a password into the form <c>sha256:...</c>, so that a settings file does not show it. This form protects a
    /// long random password; a short or common one can still be found by trying.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <returns>The text for <see cref="Pass" /> or the settings file.</returns>
    public static string HashPassword(string password) => Access.StoredCredential.Hash(password);

    /// <summary>Tells users apart in the control API, where several can have the same name.</summary>
    internal Guid Id { get; private init; } = Guid.NewGuid();

    internal StreamServerUser Copy()
    {
        StreamServerUser copy = new StreamServerUser { Id = Id, User = User, Pass = Pass };
        foreach (string ip in Ips) copy.Ips.Add(ip);
        foreach (StreamPermission permission in Permissions) copy.Permissions.Add(permission);
        return copy;
    }
}
