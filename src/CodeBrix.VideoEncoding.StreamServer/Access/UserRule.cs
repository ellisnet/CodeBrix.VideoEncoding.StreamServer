using System.Collections.Generic;
using System.Net;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>A <see cref="StreamServerUser" />, ready to be checked.</summary>
internal sealed class UserRule
{
    public const string Anyone = "any";

    /// <summary>The user name, or null for everybody.</summary>
    public StoredCredential Name { get; init; }

    /// <summary>The password, or null when any will do.</summary>
    public StoredCredential Password { get; init; }

    public IReadOnlyList<AddressRange> Addresses { get; init; }

    public IReadOnlyList<PermissionRule> Permissions { get; init; }

    public bool IsAnyone => Name == null;

    public bool Allows(AccessQuestion question)
    {
        if (IsAnyone && question.IgnoreAnyone) return false;
        return IsFrom(question.Address) && PermissionRule.Allow(Permissions, question.Action, question.Path) && IsLogin(question);
    }

    private bool IsFrom(IPAddress address)
    {
        if (Addresses.Count == 0) return true;
        foreach (AddressRange range in Addresses)
        {
            if (range.Contains(address)) return true;
        }

        return false;
    }

    private bool IsLogin(AccessQuestion question)
    {
        if (IsAnyone) return true;
        if (question.UserName == null) return false;
        if (question.Request.IsDigest)
            return !Name.IsHashed && Password is { IsHashed: false } && question.Request.CheckDigest(Name.Plain, Password.Plain);

        // Both are always compared, so that the time does not tell whether the name was right.
        bool isName = Name.Matches(question.UserName);
        bool isPassword = Password == null || Password.Matches(question.Password);
        return isName & isPassword;
    }
}
