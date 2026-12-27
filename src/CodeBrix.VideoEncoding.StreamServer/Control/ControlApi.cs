using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;
using CodeBrix.VideoEncoding.StreamServer.Settings;

namespace CodeBrix.VideoEncoding.StreamServer.Control;

/// <summary>The control API: what the server is doing, and changes to its settings, as JSON over HTTP.</summary>
internal sealed class ControlApi
{
    public const string StatusPath = "v3/codebrix/status";

    private const int DefaultItemsPerPage = 100;

    private readonly VideoStreamServer server;

    public ControlApi(VideoStreamServer server)
    {
        this.server = server;
    }

    public async Task<LiveServerReply> AnswerAsync(LiveServerRequest request, string path, IPAddress address, bool isOwnPort, CancellationToken cancellationToken)
    {
        StreamServerAction action = path == StatusPath ? StreamServerAction.Metrics : StreamServerAction.Api;
        AccessQuestion question = new AccessQuestion(action, string.Empty, request, address, "api", server.Settings.Options.AuthJwtInHttpQuery);
        (_, LiveServerReply refusal) = await server.CheckAsync(question, cancellationToken).ConfigureAwait(false);
        if (refusal != null) return refusal;
        try
        {
            JsonNode answer = await AnswerAsync(request, path.Split('/'), isOwnPort, cancellationToken).ConfigureAwait(false);
            return ToReply(200, answer ?? new JsonObject { ["status"] = "ok" });
        }
        catch (ApiException e)
        {
            return ToReply(e.StatusCode, ToError(e.Message));
        }
        catch (StreamServerSettingsException e)
        {
            return ToReply(400, ToError(e.Setting.Length == 0 ? e.Problem : $"{e.Setting}: {e.Problem}"));
        }
        catch (IOException e)
        {
            return ToReply(500, ToError(e.Message));
        }
    }

    private static LiveServerReply ToReply(int status, JsonNode json) =>
        LiveServerReply.Content(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json.ToJsonString()));

    private static JsonObject ToError(string message) => new JsonObject { ["status"] = "error", ["error"] = message };

    private static ApiException NotFound(string what) => new ApiException(404, what + " was not found.");

    /// <summary>Returns the answer, or null for a plain "ok".</summary>
    private async Task<JsonNode> AnswerAsync(LiveServerRequest request, string[] parts, bool isOwnPort, CancellationToken cancellationToken)
    {
        string method = request.Method == "HEAD" ? "GET" : request.Method;
        string first = Part(parts, 1);
        string second = Part(parts, 2);
        string third = Part(parts, 3);
        if (parts[0] != "v3") throw NotFound("This address");
        switch (first)
        {
            case "info" when parts.Length == 2:
                Require(method, "GET");
                return new JsonObject
                {
                    ["version"] = typeof(VideoStreamServer).Assembly.GetName().Version.ToString(),
                    ["started"] = server.StartedAt == null ? null : ApiObjects.ToText(server.StartedAt.Value)
                };
            case "codebrix" when second == "status" && parts.Length == 3:
                Require(method, "GET");
                return GetStatus(request);
            case "auth" when second == "jwks" && third == "refresh" && parts.Length == 4:
                Require(method, "POST");
                server.RefreshKeys();
                return null;
            case "config":
                return await AnswerConfigAsync(request, method, second, third, Rest(parts, 4), isOwnPort, cancellationToken).ConfigureAwait(false);
            case "paths":
                Require(method, "GET");
                return GetPaths(request, second, third, parts);
            case "rtsp" or "rtsps" when second is "conns" or "sessions":
                return AnswerSessions(request, method, first, second == "conns", third, Part(parts, 4));
            case "rtspconns" or "rtspsessions" or "rtspsconns" or "rtspssessions":
                bool isConnection = first.EndsWith("conns", StringComparison.Ordinal);
                return AnswerSessions(request, method, isConnection ? first[..^5] : first[..^8], isConnection, second, third);
            case "webm" when second == "sessions":
                return AnswerSessions(request, method, "webm", false, third, Part(parts, 4));
            default:
                throw NotFound("This address");
        }
    }

    private static string Part(string[] parts, int index) => index < parts.Length ? parts[index] : null;

    private static string Rest(string[] parts, int index) => index < parts.Length ? string.Join('/', parts, index, parts.Length - index) : null;

    private static void Require(string method, string wanted)
    {
        if (method != wanted) throw new ApiException(405, $"This address wants the method {wanted}.");
    }

    // ----- What is going on -----

    private JsonObject GetStatus(LiveServerRequest request)
    {
        IReadOnlyList<StreamServerPath> paths = server.GetPaths();
        int expected = 0;
        int failing = 0;
        foreach (StreamServerPath path in paths)
        {
            if (!path.IsSourceExpected) continue;
            expected++;
            if (!path.IsAvailable && path.LastError != null) failing++;
        }

        JsonObject status = new JsonObject
        {
            ["running"] = server.IsRunning,
            ["viewers"] = server.ViewerCount,
            ["maxViewers"] = server.Settings.Options.MaxViewers,
            ["sources"] = expected,
            ["sourcesFailing"] = failing
        };
        string wanted = request.GetQueryValue("path");
        if (string.IsNullOrEmpty(wanted)) return status;
        Paths.PathMatch match = server.Settings.Paths.Find(wanted);
        StreamServerPath found = Find(paths, wanted);
        status["path"] = new JsonObject
        {
            ["name"] = wanted,
            ["configured"] = match != null,
            ["available"] = found is { IsAvailable: true },
            ["failing"] = found is { IsSourceExpected: true, IsAvailable: false, LastError: not null },
            ["viewers"] = found?.ViewerCount ?? 0,
            ["maxViewers"] = match?.Settings.MaxReaders ?? 0
        };
        return status;
    }

    private static StreamServerPath Find(IReadOnlyList<StreamServerPath> paths, string name)
    {
        foreach (StreamServerPath path in paths)
        {
            if (path.Name == name) return path;
        }

        return null;
    }

    private JsonNode GetPaths(LiveServerRequest request, string second, string third, string[] parts)
    {
        IReadOnlyList<StreamServerPath> paths = server.GetPaths();
        IReadOnlyList<StreamServerViewer> viewers = server.GetViewers();
        switch (second)
        {
            case "list" when parts.Length == 3:
                List<JsonNode> items = new List<JsonNode>();
                foreach (StreamServerPath path in paths) items.Add(ApiObjects.FromPath(path, On(path.Name)));
                return ToList(request, items);
            case "get" when parts.Length > 3:
                StreamServerPath wanted = Find(paths, Rest(parts, 3)) ?? throw NotFound("The path");
                return ApiObjects.FromPath(wanted, On(wanted.Name));
            case "readers" when third is "list" or "get" && parts.Length == 4:
                StreamServerPath watched = Find(paths, request.GetQueryValue("path")) ?? throw NotFound("The path");
                List<JsonNode> readers = new List<JsonNode>();
                foreach (StreamServerViewer viewer in On(watched.Name))
                {
                    JsonObject reader = ApiObjects.FromReader(viewer);
                    if (third == "get" && viewer.Id.ToString() == request.GetQueryValue("id")) return reader;
                    readers.Add(reader);
                }

                return third == "list" ? ToList(request, readers) : throw NotFound("The viewer");
            case "static-sources" when third == "get" && parts.Length > 4:
                string name = Rest(parts, 4);
                StreamServerPath fetched = Find(paths, name) ?? throw NotFound("The path");
                if (server.Settings.Paths.Find(name)?.Settings.Kind != StreamServer.Paths.PathKind.Fetched) throw NotFound("A source that this server fetches");
                return ApiObjects.FromFetchedSource(fetched);
            default:
                throw NotFound("This address");
        }

        List<StreamServerViewer> On(string path)
        {
            List<StreamServerViewer> found = new List<StreamServerViewer>();
            foreach (StreamServerViewer viewer in viewers)
            {
                if (viewer.Path == path) found.Add(viewer);
            }

            return found;
        }
    }

    private JsonNode AnswerSessions(LiveServerRequest request, string method, string protocol, bool asConnections, string verb, string id)
    {
        switch (verb)
        {
            case "list" when id == null:
                Require(method, "GET");
                return ToList(request, GetSessions(protocol, asConnections));
            case "get" when id != null:
                Require(method, "GET");
                foreach (JsonNode session in GetSessions(protocol, asConnections))
                {
                    if ((string)session["id"] == id) return session;
                }

                throw NotFound("The session");
            case "kick" when id != null:
                Require(method, "POST");
                foreach (JsonNode session in GetSessions(protocol, asConnections))
                {
                    if ((string)session["id"] != id) continue;
                    Guid parsed = Guid.Parse(id);
                    if (!server.DisconnectViewer(parsed)) server.DisconnectSource(parsed);
                    return null;
                }

                throw NotFound("The session");
            default:
                throw NotFound("This address");
        }
    }

    private List<JsonNode> GetSessions(string protocol, bool asConnections)
    {
        List<JsonNode> sessions = new List<JsonNode>();
        StreamSourceKind publisher = protocol == "rtsps" ? StreamSourceKind.SecurePublisher : StreamSourceKind.Publisher;
        if (protocol != "webm")
        {
            foreach (StreamServerPath path in server.GetPaths())
            {
                if (path.SourceKind == publisher) sessions.Add(ApiObjects.ToSession(path));
            }
        }

        foreach (StreamServerViewer viewer in server.GetViewers())
        {
            bool isWanted = protocol == "webm" ? viewer.Protocol.StartsWith("http", StringComparison.Ordinal) : viewer.Protocol == protocol;
            if (isWanted) sessions.Add(ApiObjects.ToSession(viewer));
        }

        return asConnections ? sessions.ConvertAll<JsonNode>(session => ApiObjects.ToConnection((JsonObject)session)) : sessions;
    }

    private static JsonObject ToList(LiveServerRequest request, List<JsonNode> items)
    {
        int size = ReadNumber(request, "itemsPerPage", DefaultItemsPerPage);
        int page = ReadNumber(request, "page", 0);
        if (size == 0) throw new ApiException(400, "itemsPerPage must be 1 or more.");
        JsonArray shown = new JsonArray();
        for (long i = (long)page * size; i < items.Count && i < ((long)page + 1) * size; i++) shown.Add(items[(int)i]);
        return new JsonObject { ["itemCount"] = items.Count, ["pageCount"] = (int)(((long)items.Count + size - 1) / size), ["items"] = shown };
    }

    private static int ReadNumber(LiveServerRequest request, string name, int usual)
    {
        string text = request.GetQueryValue(name);
        if (string.IsNullOrEmpty(text)) return usual;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : throw new ApiException(400, name + " must be a number.");
    }

    // ----- Settings -----

    private async Task<JsonNode> AnswerConfigAsync(
        LiveServerRequest request, string method, string what, string verb, string name, bool isOwnPort, CancellationToken cancellationToken)
    {
        StreamServerOptions current = server.Settings.Options;
        switch (what)
        {
            case "global" when name == null && verb == "get":
                Require(method, "GET");
                return Write(ServerSettingNames.All, current);
            case "global" when name == null && verb == "patch":
                Require(method, "PATCH");
                SettingNode changes = ReadBody(request);
                await ChangeAsync(options => SettingsFile.ReadServer(options, changes, new List<string>(), includePaths: false)).ConfigureAwait(false);
                return null;
            case "path-defaults" or "pathdefaults" when name == null && verb == "get":
                Require(method, "GET");
                return Write(PathSettingNames.All, PathSettingNames.Merge(new PathOptions(), current.PathDefaults));
            case "path-defaults" or "pathdefaults" when name == null && verb == "patch":
                Require(method, "PATCH");
                SettingNode defaults = ReadBody(request);
                await ChangeAsync(options => SettingsFile.ReadPath(options, options.PathDefaults, defaults, "pathDefaults", new List<string>())).ConfigureAwait(false);
                return null;
            case "paths":
                return await AnswerPathConfigAsync(request, method, verb, name, current, ChangeAsync).ConfigureAwait(false);
            case "internal-users":
                return await AnswerUserConfigAsync(request, method, verb, name, current, ChangeAsync).ConfigureAwait(false);
            default:
                throw NotFound("This address");
        }

        Task ChangeAsync(Action<StreamServerOptions> change) => server.ChangeAsync(
            options =>
            {
                change(options);
                return options;
            },
            isOwnPort,
            cancellationToken);
    }

    private static async Task<JsonNode> AnswerPathConfigAsync(
        LiveServerRequest request, string method, string verb, string name, StreamServerOptions current, Func<Action<StreamServerOptions>, Task> changeAsync)
    {
        if (verb == "list" && name == null)
        {
            Require(method, "GET");
            List<string> names = new List<string>(current.Paths.Keys);
            names.Sort(StringComparer.Ordinal);
            return ToList(request, names.ConvertAll<JsonNode>(known => WritePath(current, known)));
        }

        if (string.IsNullOrEmpty(name)) throw NotFound("This address");
        switch (verb)
        {
            case "get":
                Require(method, "GET");
                return current.Paths.ContainsKey(name) ? WritePath(current, name) : throw NotFound("The path");
            case "add" or "replace":
                Require(method, "POST");
                SettingNode added = ReadBody(request);
                await changeAsync(options =>
                {
                    if (verb == "add" && options.Paths.ContainsKey(name)) throw new ApiException(400, "There is a path with this name already.");
                    PathOptions path = new PathOptions();
                    SettingsFile.ReadPath(options, path, added, "paths." + name, new List<string>());
                    options.Paths[name] = path;
                }).ConfigureAwait(false);
                return null;
            case "patch":
                Require(method, "PATCH");
                SettingNode changed = ReadBody(request);
                await changeAsync(options =>
                {
                    if (!options.Paths.TryGetValue(name, out PathOptions path)) throw NotFound("The path");
                    SettingsFile.ReadPath(options, path, changed, "paths." + name, new List<string>());
                }).ConfigureAwait(false);
                return null;
            case "delete":
                Require(method, "DELETE");
                await changeAsync(options =>
                {
                    if (!options.Paths.Remove(name)) throw NotFound("The path");
                }).ConfigureAwait(false);
                return null;
            default:
                throw NotFound("This address");
        }
    }

    private static async Task<JsonNode> AnswerUserConfigAsync(
        LiveServerRequest request, string method, string verb, string id, StreamServerOptions current, Func<Action<StreamServerOptions>, Task> changeAsync)
    {
        switch (verb)
        {
            case "list" when id == null:
                Require(method, "GET");
                List<JsonNode> users = new List<JsonNode>();
                foreach (StreamServerUser known in current.AuthInternalUsers) users.Add(WriteUser(known));
                return ToList(request, users);
            case "get" when id != null:
                Require(method, "GET");
                return WriteUser(current.AuthInternalUsers[IndexOf(current, id)]);
            case "add" when id == null:
                Require(method, "POST");
                StreamServerUser added = SettingValues.ReadUser(ReadBody(request), "user");
                await changeAsync(options => options.AuthInternalUsers.Add(added)).ConfigureAwait(false);
                return new JsonObject { ["status"] = "ok", ["id"] = added.Id.ToString() };
            case "patch" when id != null:
                Require(method, "PATCH");
                Members members = new Members(ReadBody(request), "user", "user", "pass", "ips", "permissions");
                await changeAsync(options => SettingValues.ReadUser(options.AuthInternalUsers[IndexOf(options, id)], members, "user")).ConfigureAwait(false);
                return null;
            case "replace" when id != null:
                Require(method, "POST");
                StreamServerUser replacement = SettingValues.ReadUser(ReadBody(request), "user");
                await changeAsync(options =>
                {
                    StreamServerUser old = options.AuthInternalUsers[IndexOf(options, id)];
                    old.User = replacement.User;
                    old.Pass = replacement.Pass;
                    old.Ips.Clear();
                    foreach (string ip in replacement.Ips) old.Ips.Add(ip);
                    old.Permissions.Clear();
                    foreach (StreamPermission permission in replacement.Permissions) old.Permissions.Add(permission);
                }).ConfigureAwait(false);
                return null;
            case "delete" when id != null:
                Require(method, "DELETE");
                await changeAsync(options => options.AuthInternalUsers.RemoveAt(IndexOf(options, id))).ConfigureAwait(false);
                return null;
            default:
                throw NotFound("This address");
        }
    }

    private static int IndexOf(StreamServerOptions options, string id)
    {
        for (int i = 0; i < options.AuthInternalUsers.Count; i++)
        {
            if (options.AuthInternalUsers[i].Id.ToString() == id) return i;
        }

        throw NotFound("The user");
    }

    private static SettingNode ReadBody(LiveServerRequest request) => SettingNode.FromJson(request.Body);

    private static JsonObject Write<TOptions>(ISetting<TOptions>[] settings, TOptions options)
    {
        JsonObject result = new JsonObject();
        foreach (ISetting<TOptions> setting in settings) result[setting.Name] = setting.Write(options);
        return result;
    }

    private static JsonNode WritePath(StreamServerOptions options, string name)
    {
        JsonObject path = Write(PathSettingNames.All, PathSettingNames.Merge(options.Paths[name], options.PathDefaults));
        path.Insert(0, "name", name);
        return path;
    }

    private static JsonNode WriteUser(StreamServerUser user)
    {
        JsonObject result = (JsonObject)SettingValues.WriteUser(user);
        result.Insert(0, "id", user.Id.ToString());
        return result;
    }
}
