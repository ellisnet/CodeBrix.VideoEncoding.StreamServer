namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Who decides whether a user name, password or token is right (setting <c>authMethod</c>).</summary>
public enum StreamServerAuthMethod
{
    /// <summary>The users in <see cref="StreamServerOptions.AuthInternalUsers" /> (<c>internal</c>).</summary>
    Internal = 0,

    /// <summary>A web address of yours that is asked every time (<c>http</c>).</summary>
    Http = 1,

    /// <summary>A signed JSON web token, for example from an OpenID Connect provider (<c>jwt</c>).</summary>
    Jwt = 2,

    /// <summary><see cref="StreamServerOptions.AccessCheck" /> alone (<c>application</c>).</summary>
    Application = 3
}
