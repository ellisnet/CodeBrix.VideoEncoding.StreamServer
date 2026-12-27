using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;
using CodeBrix.VideoEncoding.StreamServer.Control;
using CodeBrix.VideoEncoding.StreamServer.Paths;
using CodeBrix.VideoEncoding.StreamServer.Settings;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>
/// A server that takes live streams in, one for each path, and passes each on to everybody who may watch it. Streams come in
/// over RTSP or RTSPS, are fetched from another server, or are made by the application itself. They go out over RTSP and
/// RTSPS, and as WebM over HTTP and HTTPS.
/// </summary>
/// <remarks>
/// <para>
/// Inside an ASP.NET Core application, this class listens for RTSP on ports of its own, and the application passes web
/// requests to <see cref="AnswerWatchAsync" /> and <see cref="AnswerApiAsync" />. Without one, it can open ports for these too.
/// </para>
/// <para>
/// Pictures and sound are passed on as they are: VP8 and Opus. All members can be used from any thread. Events come one after
/// the other on a thread of their own, except <see cref="StreamRequested" />.
/// </para>
/// </remarks>
public sealed class VideoStreamServer : IAsyncDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan MaxRequestWait = TimeSpan.FromHours(1);

    private readonly object sync = new object();
    private readonly SemaphoreSlim changing = new SemaphoreSlim(1, 1);
    private readonly CancellationTokenSource stopping = new CancellationTokenSource();
    private readonly List<RunningListener> listeners = new List<RunningListener>();
    private readonly EventQueue eventQueue = new EventQueue();
    private readonly PathManager paths;
    private readonly ControlApi api;

    private volatile ServerSettings settings;
    private volatile AccessControl access;
    private Task ticking = Task.CompletedTask;
    private Task stopped;
    private bool isStarted;

    /// <summary>Creates a server. It does nothing until <see cref="StartAsync" />.</summary>
    /// <param name="options">The settings. They are copied; later changes need <see cref="ReloadAsync" />.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options" /> is null.</exception>
    /// <exception cref="StreamServerSettingsException">A setting cannot be used.</exception>
    public VideoStreamServer(StreamServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        settings = ServerSettings.Create(options);
        access = new AccessControl(settings, text => Report(StreamServerMessageLevel.Warning, text));
        paths = new PathManager(settings, new PathEvents(this));
        api = new ControlApi(this);
    }

    /// <summary>
    /// Raised when somebody wants to watch a path to which nobody is sending. The application can start a stream now, and make
    /// the viewer wait for it with <see cref="StreamRequestedEventArgs.WaitFor" />. It is raised at once, on the thread of the
    /// request, so return quickly.
    /// </summary>
    public event EventHandler<StreamRequestedEventArgs> StreamRequested;

    /// <summary>
    /// Raised when a stream that was started because of <see cref="StreamRequested" /> has had no viewer for some time
    /// (<see cref="PathOptions.SourceOnDemandCloseAfter" />).
    /// </summary>
    public event EventHandler<StreamServerPathEventArgs> StreamNoLongerNeeded;

    /// <summary>Raised when pictures begin to arrive on a path.</summary>
    public event EventHandler<StreamServerPathEventArgs> StreamAvailable;

    /// <summary>Raised when they have stopped, also when the viewers are kept for a while in the hope that they come back.</summary>
    public event EventHandler<StreamServerPathEventArgs> StreamUnavailable;

    /// <summary>Raised when somebody has begun to watch.</summary>
    public event EventHandler<StreamServerViewerEventArgs> ViewerJoined;

    /// <summary>Raised when somebody has ended watching.</summary>
    public event EventHandler<StreamServerViewerEventArgs> ViewerLeft;

    /// <summary>Raised for everything that is worth a line in a log.</summary>
    public event EventHandler<StreamServerMessageEventArgs> Message;

    /// <summary>Whether the server has been started and not been stopped.</summary>
    public bool IsRunning
    {
        get
        {
            lock (sync) return isStarted && stopped == null;
        }
    }

    /// <summary>When the server was started, or null.</summary>
    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>How many are watching at the moment, on all paths.</summary>
    public int ViewerCount => paths.ViewerCount;

    /// <summary>Where the server listens for <c>rtsp://</c>, or null.</summary>
    public IPEndPoint RtspEndPoint => FindEndPoint(ListenerKind.Rtsp);

    /// <summary>Where the server listens for <c>rtsps://</c>, or null.</summary>
    public IPEndPoint RtspsEndPoint => FindEndPoint(ListenerKind.Rtsps);

    /// <summary>Where the server itself offers streams over HTTP or HTTPS, or null.</summary>
    public IPEndPoint WebmEndPoint => FindEndPoint(ListenerKind.Webm);

    /// <summary>Where the server itself offers the control API, or null.</summary>
    public IPEndPoint ApiEndPoint => FindEndPoint(ListenerKind.Api);

    internal ServerSettings Settings => settings;

    /// <summary>Opens the ports and begins to fetch the streams that are wanted all the time.</summary>
    /// <param name="cancellationToken">Gives up while an earlier change is still going on.</param>
    /// <exception cref="InvalidOperationException">It was started before. A stopped server cannot be started again.</exception>
    /// <exception cref="IOException">A port cannot be opened, mostly because another program uses it.</exception>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await changing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (sync)
            {
                if (isStarted || stopped != null) throw new InvalidOperationException("The server was started before. Create another one.");
                isStarted = true;
            }

            try
            {
                foreach (Listener listener in settings.Listeners) Open(listener);
            }
            catch
            {
                await CloseAsync(FindListeners()).ConfigureAwait(false);
                lock (sync) isStarted = false;
                throw;
            }

            StartedAt = DateTimeOffset.UtcNow;
            ReportSettings();
            paths.StartFetching();
            ticking = Task.Run(TickAsync, CancellationToken.None);
        }
        finally
        {
            changing.Release();
        }
    }

    /// <summary>Ends all streams, disconnects everybody and closes the ports.</summary>
    public Task StopAsync()
    {
        lock (sync) return stopped ??= Task.Run(StopCoreAsync);
    }

    /// <summary>
    /// Goes over to other settings. Viewers and publishers whom the change does not concern stay connected: only changed
    /// paths, users who are no longer allowed, and changed ports are interrupted.
    /// </summary>
    /// <param name="options">All settings, not only the changed ones.</param>
    /// <param name="cancellationToken">Gives up while an earlier change is still going on.</param>
    /// <exception cref="StreamServerSettingsException">A setting cannot be used. The old settings stay in force.</exception>
    /// <exception cref="IOException">A port cannot be opened. The old settings stay in force.</exception>
    public Task ReloadAsync(StreamServerOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ChangeAsync(_ => options, isFromOwnApi: false, cancellationToken);
    }

    /// <summary>
    /// Answers a web request of somebody who wants to watch. Send the reply's status and headers, and then
    /// <see cref="LiveServerReply.WriteBodyAsync" />, which for a stream goes on until the viewer leaves. Call it in every case:
    /// it also gives the viewer's place back.
    /// </summary>
    /// <param name="request">The request. Give the viewer's own address, not that of a proxy.</param>
    /// <param name="path">The path that is wanted, for example <c>cam</c>, without the part that belongs to your application.</param>
    /// <param name="cancellationToken">Gives up; use the one that tells that the client has gone.</param>
    /// <returns>The reply: the stream, a question for the login, a redirect or a refusal.</returns>
    public Task<LiveServerReply> AnswerWatchAsync(LiveServerRequest request, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(path);
        return WatchAsync(request, path.Trim('/'), request.RemoteEndPoint.Address, isHttp: true, cancellationToken);
    }

    /// <summary>
    /// Answers a web request to the control API. Send the reply's status and headers, and then
    /// <see cref="LiveServerReply.WriteBodyAsync" />.
    /// </summary>
    /// <param name="request">The request with its body. Give the client's own address, not that of a proxy.</param>
    /// <param name="path">What is wanted, beginning with <c>v3/</c>, without the part that belongs to your application.</param>
    /// <param name="cancellationToken">Gives up; use the one that tells that the client has gone.</param>
    /// <returns>The reply, in JSON.</returns>
    public Task<LiveServerReply> AnswerApiAsync(LiveServerRequest request, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(path);
        return api.AnswerAsync(request, path.Trim('/'), request.RemoteEndPoint.Address, isOwnPort: false, cancellationToken);
    }

    /// <summary>
    /// Offers a stream that the application makes itself. The path must be in the settings with the source <c>publisher</c>,
    /// and the settings decide who may watch.
    /// </summary>
    /// <param name="path">The path, for example <c>cam</c>.</param>
    /// <param name="stream">The stream. It stays the application's own: completing or disposing it ends it here.</param>
    /// <param name="viewerAccess">
    /// Who else may watch this stream, or null for only those whom the settings allow. Not tied to
    /// <see cref="PathOptions.PublisherSetsAccess" />.
    /// </param>
    /// <exception cref="ArgumentException">The path is not in the settings, or has another source.</exception>
    /// <exception cref="InvalidOperationException">Somebody is sending a stream to this path already.</exception>
    public void AddStream(string path, LiveStream stream, ViewerAccess viewerAccess = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(stream);
        string name = path.Trim('/');
        PathMatch match = settings.Paths.Find(name) ?? throw new ArgumentException($"The settings have no path for {name}.", nameof(path));
        if (match.Settings.Kind != PathKind.Publisher) throw new ArgumentException($"The path {name} has another source in the settings.", nameof(path));
        paths.Add(name, match, stream, viewerAccess);
    }

    /// <summary>Takes a stream of the application away. Its viewers here are disconnected; the stream itself goes on.</summary>
    /// <param name="path">The path.</param>
    /// <returns>False when the application has no stream there.</returns>
    public bool RemoveStream(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return paths.End(path.Trim('/'), onlyOwn: true);
    }

    /// <summary>The addresses at which a path can be watched, the best first, as a publisher is told them.</summary>
    /// <param name="path">The path.</param>
    /// <param name="host">The server's name or address, used unless <see cref="StreamServerOptions.PublicHost" /> is set.</param>
    /// <param name="userName">
    /// A user name to put in, or null. The password is written as <c>{password}</c>, and unencrypted addresses are left out
    /// when there are encrypted ones.
    /// </param>
    /// <returns>The addresses.</returns>
    public IReadOnlyList<string> GetViewerAddresses(string path, string host, string userName = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return ViewerAddressBuilder.Build(settings.Options, FindListeners(), path.Trim('/'), host, userName);
    }

    /// <summary>The paths of the settings, and those in use that match an expression.</summary>
    /// <returns>A list of its own, in the order of the names.</returns>
    public IReadOnlyList<StreamServerPath> GetPaths() => paths.GetPaths();

    /// <summary>Everybody who is watching, or about to.</summary>
    /// <returns>A list of its own; who came first is first.</returns>
    public IReadOnlyList<StreamServerViewer> GetViewers() => paths.GetViewers();

    /// <summary>Disconnects a viewer. A player may come back at once, if it still may.</summary>
    /// <param name="id">The viewer's <see cref="StreamServerViewer.Id" />.</param>
    /// <returns>False when there is no such viewer any more.</returns>
    public bool DisconnectViewer(Guid id) => paths.DisconnectViewer(id);

    /// <summary>Disconnects whoever sends a stream to a path, and ends the stream for its viewers.</summary>
    /// <param name="path">The path.</param>
    /// <returns>False when nobody sends one.</returns>
    public bool DisconnectPublisher(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return paths.End(path.Trim('/'), onlyOwn: false);
    }

    /// <summary>Stops the server, see <see cref="StopAsync" />.</summary>
    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    internal bool DisconnectSource(Guid id) => paths.EndSource(id);

    internal void RefreshKeys() => access.RefreshKeys();

    /// <summary>Checks a login, and answers a wrong one late.</summary>
    /// <returns>Null when it is allowed; otherwise the reply.</returns>
    internal async Task<(AccessAnswer Answer, LiveServerReply Refusal)> CheckAsync(AccessQuestion question, CancellationToken cancellationToken)
    {
        AccessGrant grant = question.Action == StreamServerAction.Read ? paths.FindGrant(question.Path) : null;
        AccessAnswer answer = await access.CheckAsync(question, grant, cancellationToken).ConfigureAwait(false);
        if (answer.IsAllowed) return (answer, null);
        if (question.HasLogin)
        {
            Report(StreamServerMessageLevel.Warning, $"{question.Address} was refused: {SettingValues.ToText(question.Action)}{(question.Path.Length == 0 ? string.Empty : " on " + Shorten(question.Path))}.");

            // Trying passwords must be slow, and the time must not tell anything.
            double wait = Random.Shared.NextDouble() * settings.Options.MaxLoginDelay.TotalMilliseconds;
            await Task.Delay(TimeSpan.FromMilliseconds(wait), cancellationToken).ConfigureAwait(false);
        }

        return (answer, LiveServerReply.AskLogin());
    }

    /// <summary>Changes the settings; one change after the other.</summary>
    internal async Task ChangeAsync(Func<StreamServerOptions, StreamServerOptions> change, bool isFromOwnApi, CancellationToken cancellationToken)
    {
        await changing.WaitAsync(cancellationToken).ConfigureAwait(false);
        bool isDeferred = false;
        try
        {
            ServerSettings changed = ServerSettings.Create(change(settings.Options.Copy()));
            if (!IsRunning)
            {
                ObjectDisposedException.ThrowIf(stopped != null, this);
                Use(changed);
                return;
            }

            if (isFromOwnApi && settings.FindListener(ListenerKind.Api)?.Signature != changed.FindListener(ListenerKind.Api)?.Signature)
            {
                // The port over which this request came is about to close. Its answer has to go out first.
                isDeferred = true;
                _ = Task.Run(() => ApplyLaterAsync(changed), CancellationToken.None);
                return;
            }

            await ApplyAsync(changed).ConfigureAwait(false);
        }
        finally
        {
            if (!isDeferred) changing.Release();
        }
    }

    internal void Report(StreamServerMessageLevel level, string text)
    {
        StreamServerMessageEventArgs args = new StreamServerMessageEventArgs(level, text);
        eventQueue.Add(() => Message?.Invoke(this, args));
    }

    // Whatever a client writes, a log gets one line of it.
    private static string Shorten(string path) => PathName.FindProblem(path) == null ? path : "an unusable path";

    private async Task ApplyLaterAsync(ServerSettings changed)
    {
        try
        {
            await Task.Delay(300).ConfigureAwait(false);
            await ApplyAsync(changed).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Report(StreamServerMessageLevel.Error, $"The new settings could not be used: {e.Message}");
        }
        finally
        {
            changing.Release();
        }
    }

    private async Task ApplyAsync(ServerSettings changed)
    {
        List<RunningListener> closing = new List<RunningListener>();
        List<Listener> opening = new List<Listener>();
        foreach (RunningListener running in FindListeners())
        {
            if (changed.FindListener(running.Settings.Kind)?.Signature != running.Settings.Signature) closing.Add(running);
        }

        foreach (Listener wanted in changed.Listeners)
        {
            if (FindRunning(wanted.Kind)?.Settings.Signature != wanted.Signature) opening.Add(wanted);
        }

        await CloseAsync(closing).ConfigureAwait(false);
        List<RunningListener> opened = new List<RunningListener>();
        try
        {
            foreach (Listener wanted in opening) opened.Add(Open(wanted));
        }
        catch (IOException)
        {
            await CloseAsync(opened).ConfigureAwait(false);
            foreach (RunningListener old in closing)
            {
                try
                {
                    Open(old.Settings);
                }
                catch (IOException e)
                {
                    Report(StreamServerMessageLevel.Error, e.Message);
                }
            }

            throw;
        }

        Use(changed);
        ReportSettings();
    }

    private void Use(ServerSettings changed)
    {
        access = new AccessControl(changed, text => Report(StreamServerMessageLevel.Warning, text), access);
        settings = changed;
        if (IsRunning) paths.Apply(changed, access);
        else paths.Prepare(changed);
    }

    private RunningListener Open(Listener listener)
    {
        try
        {
            RunningListener running = RunningListener.Start(listener, kind => new ServerHandler(kind, AnswerAsync));
            lock (sync) listeners.Add(running);
            Report(StreamServerMessageLevel.Information, $"Listening on {running.EndPoint} ({ToText(listener)}).");
            return running;
        }
        catch (SocketException e)
        {
            string udp = listener.Options.AllowUdp && listener.Options.UdpPort != 0 ? $" and UDP {listener.Options.UdpPort} and {listener.Options.UdpPort + 1}" : string.Empty;
            throw new IOException($"The port {listener.Options.Port}{udp} for {ToText(listener)} cannot be opened: {e.Message}", e);
        }
    }

    private async Task CloseAsync(IReadOnlyList<RunningListener> closing)
    {
        lock (sync)
        {
            foreach (RunningListener listener in closing) listeners.Remove(listener);
        }

        List<Task> tasks = new List<Task>();
        foreach (RunningListener listener in closing) tasks.Add(listener.StopAsync());
        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private async Task StopCoreAsync()
    {
        await changing.WaitAsync().ConfigureAwait(false);
        try
        {
            stopping.CancelAfter(TimeSpan.Zero);
            paths.Close();
            await CloseAsync(FindListeners()).ConfigureAwait(false);
            await ticking.ConfigureAwait(false);
            access.Dispose();
            await eventQueue.CompleteAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        finally
        {
            changing.Release();
        }
    }

    private async Task TickAsync()
    {
        using PeriodicTimer timer = new PeriodicTimer(TickInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stopping.Token).ConfigureAwait(false)) paths.Tick();
        }
        catch (OperationCanceledException)
        {
            // The server has stopped.
        }
    }

    private RunningListener[] FindListeners()
    {
        lock (sync) return listeners.ToArray();
    }

    private RunningListener FindRunning(ListenerKind kind) => Array.Find(FindListeners(), listener => listener.Settings.Kind == kind);

    private IPEndPoint FindEndPoint(ListenerKind kind) => FindRunning(kind)?.EndPoint;

    private static string ToText(Listener listener) => listener.Kind switch
    {
        ListenerKind.Rtsp => "rtsp",
        ListenerKind.Rtsps => "rtsps",
        ListenerKind.Webm => listener.Options.Certificate == null ? "http" : "https",
        _ => listener.Options.Certificate == null ? "control API over http" : "control API over https"
    };

    private void ReportSettings()
    {
        StreamServerOptions options = settings.Options;
        foreach (string warning in options.Warnings) Report(StreamServerMessageLevel.Warning, warning);
        if (options.AuthMethod == StreamServerAuthMethod.Internal && options.AuthInternalUsers.Count == 0)
            Report(StreamServerMessageLevel.Warning, "There are no users (authInternalUsers), so nobody may publish or use the control API.");
        if (options.Paths.Count == 0) Report(StreamServerMessageLevel.Warning, "There are no paths. \"all_others\" allows every name.");
        foreach (string address in new[] { options.AuthHttpAddress, options.AuthJwtJwks, options.AuthJwtOpenIdConfiguration })
        {
            if (address != null && new Uri(address) is { Scheme: "http", IsLoopback: false } uri)
                Report(StreamServerMessageLevel.Warning, $"Logins depend on {uri.Host}, which is asked without encryption.");
        }

        foreach (Listener listener in settings.Listeners)
        {
            if (listener.Options.Certificate == null && !IPAddress.IsLoopback(listener.Options.ListenAddress))
                Report(StreamServerMessageLevel.Information, $"Passwords and pictures on port {listener.Options.Port} ({ToText(listener)}) are not encrypted.");
        }
    }

    private Task<LiveServerReply> AnswerAsync(ListenerKind kind, LiveServerRequest request, CancellationToken cancellationToken)
    {
        string path = request.Path.Trim('/');
        switch (kind)
        {
            case ListenerKind.Webm:
                return WatchAsync(request, path, ForwardedAddress.Find(request, settings.WebmTrustedProxies), isHttp: true, cancellationToken);
            case ListenerKind.Api:
                return api.AnswerAsync(request, path, ForwardedAddress.Find(request, settings.ApiTrustedProxies), isOwnPort: true, cancellationToken);
            default:
                return request.Action == LiveServerAction.Publish
                    ? PublishAsync(request, path, cancellationToken)
                    : WatchAsync(request, path, request.RemoteEndPoint.Address, isHttp: false, cancellationToken);
        }
    }

    private async Task<LiveServerReply> WatchAsync(LiveServerRequest request, string path, IPAddress address, bool isHttp, CancellationToken cancellationToken)
    {
        if (isHttp && request.Method is not ("GET" or "HEAD")) return LiveServerReply.Refuse(405).WithHeader("Allow", "GET, HEAD");
        ServerSettings current = settings;
        AccessQuestion question = new AccessQuestion(
            StreamServerAction.Read, path, request, address, isHttp ? "webm" : "rtsp", allowTokenInQuery: !isHttp || current.Options.AuthJwtInHttpQuery);
        (AccessAnswer answer, LiveServerReply refusal) = await CheckAsync(question, cancellationToken).ConfigureAwait(false);
        if (refusal != null) return refusal;

        PathMatch match = current.Paths.Find(path);
        if (match == null) return LiveServerReply.Refuse(404);
        if (match.Settings.Kind == PathKind.Redirect) return Redirect(request, path, match.Fill(match.Settings.Redirect, request.Query), isHttp);
        JoinResult result = await paths.JoinAsync(question, answer, isHttp, match, cancellationToken).ConfigureAwait(false);
        if (result.IsFull) return LiveServerReply.Refuse(503, "All places are taken.");
        if (result.Stream != null) return LiveServerReply.Watch(result.Stream, result.Entry, result.Entry);
        return match.Settings.Fallback == null ? LiveServerReply.Refuse(404) : Redirect(request, path, match.Fill(match.Settings.Fallback, request.Query), isHttp);
    }

    private LiveServerReply Redirect(LiveServerRequest request, string path, string target, bool isHttp)
    {
        bool isWebAddress = target.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        if (!target.StartsWith('/')) return isWebAddress == isHttp ? LiveServerReply.Redirect(target) : LiveServerReply.Refuse(404);
        if (isHttp)
        {
            // Whatever the application has in front of the path stays there.
            string prefix = request.Path.EndsWith("/" + path, StringComparison.Ordinal) ? request.Path.Substring(0, request.Path.Length - path.Length - 1) : string.Empty;
            return LiveServerReply.Redirect(prefix + target);
        }

        RunningListener listener = FindRunning(request.IsSecure ? ListenerKind.Rtsps : ListenerKind.Rtsp);
        if (listener?.EndPoint == null || string.IsNullOrEmpty(request.Host)) return LiveServerReply.Refuse(404);
        return LiveServerReply.Redirect($"{(request.IsSecure ? "rtsps" : "rtsp")}://{request.Host}:{listener.EndPoint.Port}{target}");
    }

    private async Task<LiveServerReply> PublishAsync(LiveServerRequest request, string path, CancellationToken cancellationToken)
    {
        AccessQuestion question = new AccessQuestion(StreamServerAction.Publish, path, request, request.RemoteEndPoint.Address, "rtsp", allowTokenInQuery: true);
        (AccessAnswer answer, LiveServerReply refusal) = await CheckAsync(question, cancellationToken).ConfigureAwait(false);
        if (refusal != null) return refusal;

        PathMatch match = settings.Paths.Find(path);
        if (match == null) return LiveServerReply.Refuse(404);
        if (match.Settings.Kind != PathKind.Publisher) return LiveServerReply.Refuse(409);
        ViewerAccess wish;
        try
        {
            wish = ViewerAccess.FromRequest(request);
        }
        catch (FormatException)
        {
            return LiveServerReply.Refuse(400);
        }

        if (wish != null && !match.Settings.PublisherSetsAccess)
        {
            Report(StreamServerMessageLevel.Warning, $"{path}: the publisher {request.RemoteEndPoint} wants to decide who may watch, but publisherSetsAccess is off there.");
            return LiveServerReply.Refuse(403);
        }

        PathSource source = paths.Publish(question, answer, match, request.Description, wish);
        if (source == null)
        {
            Report(StreamServerMessageLevel.Warning, $"{path}: {request.RemoteEndPoint} wants to publish, but the path is taken.");
            return LiveServerReply.Refuse(409);
        }

        List<string> addresses = ViewerAddressBuilder.Build(settings.Options, FindListeners(), path, request.Host, wish == null || wish.IsAnonymous ? null : wish.UserName);
        return ViewerAccess.AddTo(LiveServerReply.Publish(source.Relay, source.Relay), wish != null, addresses.ToArray());
    }

    /// <summary>Turns what happens on paths into events and messages.</summary>
    private sealed class PathEvents : IPathEvents
    {
        private readonly VideoStreamServer server;

        public PathEvents(VideoStreamServer server)
        {
            this.server = server;
        }

        public void OnAvailable(StreamServerPath path)
        {
            StreamServerPathEventArgs args = new StreamServerPathEventArgs(path);
            server.eventQueue.Add(() => server.StreamAvailable?.Invoke(server, args));
            string from = path.SourceEndPoint == null ? "the application" : path.SourceEndPoint.ToString();
            OnMessage(StreamServerMessageLevel.Information, $"{path.Name}: a stream has begun, {path.Width}x{path.Height}{(path.HasAudio ? " with sound" : string.Empty)}, from {from}.");
        }

        public void OnUnavailable(StreamServerPath path)
        {
            StreamServerPathEventArgs args = new StreamServerPathEventArgs(path);
            server.eventQueue.Add(() => server.StreamUnavailable?.Invoke(server, args));
            OnMessage(StreamServerMessageLevel.Information, $"{path.Name}: the stream has stopped.");
        }

        public void OnNoLongerNeeded(StreamServerPath path)
        {
            StreamServerPathEventArgs args = new StreamServerPathEventArgs(path);
            server.eventQueue.Add(() => server.StreamNoLongerNeeded?.Invoke(server, args));
        }

        public void OnJoined(StreamServerViewer viewer)
        {
            StreamServerViewerEventArgs args = new StreamServerViewerEventArgs(viewer);
            server.eventQueue.Add(() => server.ViewerJoined?.Invoke(server, args));
            OnMessage(StreamServerMessageLevel.Information, $"{viewer.Path}: {viewer.RemoteEndPoint} is watching over {viewer.Protocol}.");
        }

        public void OnLeft(StreamServerViewer viewer)
        {
            StreamServerViewerEventArgs args = new StreamServerViewerEventArgs(viewer);
            server.eventQueue.Add(() => server.ViewerLeft?.Invoke(server, args));
            OnMessage(StreamServerMessageLevel.Information, $"{viewer.Path}: {viewer.RemoteEndPoint} has left.");
        }

        public void OnMessage(StreamServerMessageLevel level, string text) => server.Report(level, text);

        public TimeSpan Request(StreamRequestedEventArgs request)
        {
            try
            {
                server.StreamRequested?.Invoke(server, request);
            }
            catch (Exception e)
            {
                OnMessage(StreamServerMessageLevel.Error, $"{request.Path}: the application could not start the stream. {e.Message}");
                return TimeSpan.Zero;
            }

            return request.WaitFor < TimeSpan.Zero ? TimeSpan.Zero : request.WaitFor < MaxRequestWait ? request.WaitFor : MaxRequestWait;
        }
    }
}
