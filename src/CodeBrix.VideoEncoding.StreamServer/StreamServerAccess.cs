using System;
using System.Collections.Generic;
using System.Text.Json;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>What <see cref="StreamServerOptions.AccessCheck" /> is asked: who wants to do what.</summary>
public sealed class StreamServerAccess
{
    private readonly JsonElement claims;

    internal StreamServerAccess(AccessQuestion question, AccessAnswer answer)
    {
        Action = question.Action;
        Path = question.Path;
        Request = question.Request;
        Token = question.Token;
        UserName = answer == null ? question.UserName : answer.UserName;
        IsAuthenticated = answer != null && answer.UserName.Length > 0;
        if (answer != null) claims = answer.Claims;
    }

    /// <summary>What is wanted.</summary>
    public StreamServerAction Action { get; }

    /// <summary>The path, without a slash in front. Empty for the control API.</summary>
    public string Path { get; }

    /// <summary>The request itself: address, query, headers, and the login as it was given.</summary>
    public LiveServerRequest Request { get; }

    /// <summary>The token that was given, or null.</summary>
    public string Token { get; }

    /// <summary>
    /// Whether <see cref="UserName" /> has been checked already. With <see cref="StreamServerAuthMethod.Application" /> it
    /// never has: that is up to the check itself.
    /// </summary>
    public bool IsAuthenticated { get; }

    /// <summary>The user name, or the subject of the token. Null or empty for somebody without a login.</summary>
    public string UserName { get; }

    /// <summary>The values of a claim of the token.</summary>
    /// <param name="name">The claim's name. Full stops look inside: <c>realm_access.roles</c>.</param>
    /// <returns>The values as text; empty when there is no such claim, or no checked token.</returns>
    public IReadOnlyList<string> GetClaims(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return TokenClaims.GetValues(claims, name);
    }
}
