using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.StreamServer.Settings;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Decides who may do what, by the settings of the moment.</summary>
internal sealed class AccessControl : IDisposable
{
    /// <summary>What a viewing link is for. A token with it works as a viewing link, and as nothing else.</summary>
    public const string ViewingLinkAudience = "codebrix-stream-viewing-link";

    /// <summary>The claim of a viewing link that names its path.</summary>
    public const string ViewingLinkPathClaim = "stream_path";

    private readonly ServerSettings settings;
    private readonly Action<string> report;
    private readonly string keySignature;
    private readonly KeySource keys;
    private readonly ServiceClient service;

    /// <param name="settings">The settings.</param>
    /// <param name="report">Takes a sentence about something that does not work.</param>
    /// <param name="previous">The one from before a reload, whose keys are used further when they are still the right ones.</param>
    public AccessControl(ServerSettings settings, Action<string> report, AccessControl previous = null)
    {
        this.settings = settings;
        this.report = report;
        StreamServerOptions options = settings.Options;
        if (options.AuthMethod == StreamServerAuthMethod.Http) service = new ServiceClient(NullIfEmpty(options.AuthHttpFingerprint), options.ReadTimeout);
        if (options.AuthMethod != StreamServerAuthMethod.Jwt) return;
        keySignature = string.Join('\n', options.AuthJwtJwks, options.AuthJwtOpenIdConfiguration, options.AuthJwtJwksFingerprint, options.ReadTimeout, string.Join('\n', options.AuthJwtPublicKeys));
        keys = previous != null && previous.keySignature == keySignature
            ? previous.keys
            : new KeySource(settings.JwtKeys, options.AuthJwtJwks, options.AuthJwtOpenIdConfiguration, NullIfEmpty(options.AuthJwtJwksFingerprint), options.ReadTimeout, report);
    }

    /// <summary>Asks for fresh keys with the next token.</summary>
    public void RefreshKeys() => keys?.Refresh();

    /// <param name="question">Who wants what.</param>
    /// <param name="grant">What the stream's publisher wished, or null.</param>
    /// <param name="cancellationToken">Gives up.</param>
    public async Task<AccessAnswer> CheckAsync(AccessQuestion question, AccessGrant grant, CancellationToken cancellationToken)
    {
        if (question.Action != StreamServerAction.Read) grant = null;
        AccessAnswer answer = await CheckViewingLinkAsync(question).ConfigureAwait(false);
        if (!answer.IsAllowed && grant != null && grant.Allows(question.UserName, question.Password)) answer = AccessAnswer.Yes(grant.UserName);
        if (!answer.IsAllowed)
        {
            question.IgnoreAnyone = grant != null;
            answer = settings.Options.AuthMethod switch
            {
                StreamServerAuthMethod.Internal => CheckUsers(question),
                StreamServerAuthMethod.Http => await AskServiceAsync(question, cancellationToken).ConfigureAwait(false),
                StreamServerAuthMethod.Jwt => await CheckTokenAsync(question, cancellationToken).ConfigureAwait(false),
                _ => await AskApplicationAsync(question, null, cancellationToken).ConfigureAwait(false)
                    ? AccessAnswer.Yes(question.UserName)
                    : AccessAnswer.No
            };
            if (settings.Options.AuthMethod == StreamServerAuthMethod.Application) return answer;
        }

        if (!answer.IsAllowed || settings.Options.AccessCheck == null) return answer;
        return await AskApplicationAsync(question, answer, cancellationToken).ConfigureAwait(false) ? answer : AccessAnswer.No;
    }

    /// <summary>
    /// Whether somebody who came in earlier would still be let in by the users of the settings. Tokens and login services
    /// have decided for as long as the connection lasts.
    /// </summary>
    public bool WouldStillAllow(AccessQuestion question, AccessGrant grant, bool cameWithLink)
    {
        if (settings.Options.AuthMethod != StreamServerAuthMethod.Internal || cameWithLink) return true;
        return (grant != null && grant.Allows(question.UserName, question.Password)) || CheckUsers(question).IsAllowed;
    }

    public void Dispose()
    {
        keys?.Dispose();
        service?.Dispose();
    }

    private static string NullIfEmpty(string text) => string.IsNullOrEmpty(text) ? null : text;

    private AccessAnswer CheckUsers(AccessQuestion question)
    {
        foreach (UserRule user in settings.Users)
        {
            if (user.Allows(question)) return AccessAnswer.Yes(user.IsAnyone ? null : question.UserName);
        }

        return AccessAnswer.No;
    }

    private async Task<AccessAnswer> CheckViewingLinkAsync(AccessQuestion question)
    {
        if (question.Action != StreamServerAction.Read || question.Token == null || settings.ViewingLinkKeys.Count == 0) return AccessAnswer.No;
        TokenResult token = await TokenChecker.CheckAsync(question.Token, settings.ViewingLinkKeys, null, ViewingLinkAudience, needsExpiry: true).ConfigureAwait(false);
        if (!token.IsValid) return AccessAnswer.No;
        List<string> paths = TokenClaims.GetValues(token.Claims, ViewingLinkPathClaim);
        return paths.Count == 1 && paths[0] == question.Path
            ? AccessAnswer.Yes(token.Subject, token.ExpiresAt, token.Claims).AsLink()
            : AccessAnswer.No;
    }

    private async Task<AccessAnswer> CheckTokenAsync(AccessQuestion question, CancellationToken cancellationToken)
    {
        if (!question.IgnoreAnyone && PermissionRule.Allow(settings.JwtExclude, question.Action, question.Path)) return AccessAnswer.Yes(null);
        if (question.Token == null) return AccessAnswer.No;
        KeySnapshot known = await keys.GetAsync(cancellationToken).ConfigureAwait(false);
        if (known == null) return AccessAnswer.No;
        TokenResult token = await CheckTokenAsync(question.Token, known).ConfigureAwait(false);
        if (token.IsUnknownKey)
        {
            KeySnapshot newer = await keys.GetNewerAsync(known, cancellationToken).ConfigureAwait(false);
            if (!ReferenceEquals(newer, known)) token = await CheckTokenAsync(question.Token, newer).ConfigureAwait(false);
        }

        if (!token.IsValid) return Refuse(question, token.Problem);
        foreach (string audience in token.Audiences)
        {
            if (audience == ViewingLinkAudience) return Refuse(question, "it is a viewing link");
        }

        foreach (KeyValuePair<string, IList<string>> required in settings.Options.AuthJwtRequiredClaims)
        {
            if (!HasOneOf(TokenClaims.GetValues(token.Claims, required.Key), required.Value)) return Refuse(question, $"the claim \"{required.Key}\" is missing or has another value");
        }

        IReadOnlyList<PermissionRule> permissions;
        try
        {
            permissions = TokenClaims.GetPermissions(token.Claims, settings.Options.AuthJwtClaimKey) ?? settings.JwtDefaultPermissions;
        }
        catch (FormatException e)
        {
            return Refuse(question, e.Message);
        }

        return PermissionRule.Allow(permissions, question.Action, question.Path)
            ? AccessAnswer.Yes(token.Subject, token.ExpiresAt, token.Claims)
            : Refuse(question, "it does not allow this");
    }

    private Task<TokenResult> CheckTokenAsync(string token, KeySnapshot known) => TokenChecker.CheckAsync(
        token, known.Keys, NullIfEmpty(settings.Options.AuthJwtIssuer) ?? known.Issuer, NullIfEmpty(settings.Options.AuthJwtAudience), needsExpiry: false);

    private AccessAnswer Refuse(AccessQuestion question, string problem)
    {
        report($"A token from {question.Address} was refused: {problem}.");
        return AccessAnswer.No;
    }

    private static bool HasOneOf(List<string> values, IList<string> wanted)
    {
        foreach (string value in values)
        {
            if (wanted.Contains(value)) return true;
        }

        return false;
    }

    private async Task<AccessAnswer> AskServiceAsync(AccessQuestion question, CancellationToken cancellationToken)
    {
        if (!question.IgnoreAnyone && PermissionRule.Allow(settings.HttpExclude, question.Action, question.Path)) return AccessAnswer.Yes(null);
        try
        {
            (int status, string body) = await service.PostJsonAsync(settings.Options.AuthHttpAddress, ToJson(question), cancellationToken).ConfigureAwait(false);
            if (status is < 200 or > 299) return AccessAnswer.No;
            DateTimeOffset? expiresAt = ReadExpiry(body);
            return expiresAt <= DateTimeOffset.UtcNow ? AccessAnswer.No : AccessAnswer.Yes(question.UserName, expiresAt);
        }
        catch (IOException e)
        {
            report($"The login service could not be asked: {e.Message}");
            return AccessAnswer.No;
        }
    }

    private static byte[] ToJson(AccessQuestion question)
    {
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("ip", question.Address.ToString());
            writer.WriteString("user", question.UserName ?? string.Empty);
            writer.WriteString("password", question.Password ?? string.Empty);
            writer.WriteString("token", question.Token ?? string.Empty);
            writer.WriteString("action", SettingValues.ToText(question.Action));
            writer.WriteString("path", question.Path);
            writer.WriteString("protocol", question.Protocol);
            writer.WriteNull("id");
            writer.WriteString("query", question.Request.Query);
            writer.WriteString("userAgent", question.Request.UserAgent);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    private static DateTimeOffset? ReadExpiry(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("expireAt", out JsonElement expiry) &&
                expiry.ValueKind == JsonValueKind.String && expiry.TryGetDateTimeOffset(out DateTimeOffset value) ? value : null;
        }
        catch (JsonException)
        {
            // An answer needs no content.
            return null;
        }
    }

    private async Task<bool> AskApplicationAsync(AccessQuestion question, AccessAnswer answer, CancellationToken cancellationToken)
    {
        try
        {
            return await settings.Options.AccessCheck(new StreamServerAccess(question, answer), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            report($"The application's access check failed: {e.Message}");
            return false;
        }
    }
}
