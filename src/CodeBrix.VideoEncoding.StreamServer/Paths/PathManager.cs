using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;
using CodeBrix.VideoEncoding.StreamServer.Settings;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>Brings together those who send streams and those who watch them.</summary>
internal sealed class PathManager
{
    private readonly object sync = new object();
    private readonly Dictionary<string, LivePath> paths = new Dictionary<string, LivePath>(StringComparer.Ordinal);
    private readonly IPathEvents events;

    private ServerSettings settings;
    private int viewerCount;
    private bool isClosed;

    public PathManager(ServerSettings settings, IPathEvents events)
    {
        this.settings = settings;
        this.events = events;
    }

    public int ViewerCount
    {
        get
        {
            lock (sync) return viewerCount;
        }
    }

    /// <summary>What the publisher of a path wished about its viewers, or null.</summary>
    public AccessGrant FindGrant(string name)
    {
        lock (sync) return paths.TryGetValue(name, out LivePath path) ? path.Grant : null;
    }

    /// <summary>Begins to fetch the streams that are wanted all the time.</summary>
    public void StartFetching()
    {
        lock (sync)
        {
            if (isClosed) return;
            foreach (PathSettings single in settings.Paths.Single.Values)
            {
                if (single.Kind != PathKind.Fetched || single.OnDemand) continue;
                LivePath path = GetOrCreate(single.Name, new PathMatch(single, [single.Name]));
                StartFetching(path, string.Empty);
            }
        }
    }

    /// <summary>Lets somebody watch, waiting for a stream that is about to come.</summary>
    public async Task<JoinResult> JoinAsync(AccessQuestion question, AccessAnswer answer, bool isHttp, PathMatch match, CancellationToken cancellationToken)
    {
        LivePath path;
        Task<LiveStream> ready;
        TimeSpan patience = TimeSpan.Zero;
        bool isMissing;
        lock (sync)
        {
            if (isClosed) return JoinResult.Nothing;
            path = GetOrCreate(question.Path, match);
            JoinResult now = TryEnter(path, question, answer, isHttp);
            if (now != null)
            {
                ForgetIfIdle(path);
                return now;
            }

            path.WaitingCount++;
            path.UnusedSince = 0;
            ready = path.Ready.Task;
            isMissing = path.Settings.Kind == PathKind.Publisher && path.Source is not { IsEnded: false };
            if (path.Settings.Kind == PathKind.Fetched) StartFetching(path, question.Request.Query);
            if (!isMissing) patience = path.Settings.StartTimeout;
        }

        try
        {
            if (isMissing)
            {
                patience = events.Request(new StreamRequestedEventArgs(path.Name, question.Request.Query, answer.UserName, new IPEndPoint(question.Address, question.Request.RemoteEndPoint.Port)));
                if (patience > TimeSpan.Zero)
                {
                    lock (sync) path.WasRequested = true;
                }
            }

            if (patience > TimeSpan.Zero) await ready.WaitAsync(patience, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Said by the result.
        }
        finally
        {
            lock (sync)
            {
                path.WaitingCount--;
                if (path.Viewers.Count == 0) path.UnusedSince = Now;
            }
        }

        lock (sync)
        {
            JoinResult later = isClosed ? null : TryEnter(path, question, answer, isHttp);
            ForgetIfIdle(path);
            return later ?? JoinResult.Nothing;
        }
    }

    /// <summary>Takes a new publisher in. Null when the path is taken.</summary>
    public PathSource Publish(AccessQuestion question, AccessAnswer answer, PathMatch match, LiveMediaDescription description, ViewerAccess access)
    {
        List<Action> after = new List<Action>();
        PathSource source;
        LivePath path;
        lock (sync)
        {
            if (isClosed) return null;
            path = GetOrCreate(question.Path, match);
            PathSource old = path.Source;
            if (old != null)
            {
                bool isActive = !old.IsEnded;
                bool isOther = !old.IsSamePublisher(question, answer.UserName);
                if (isActive && (old.Own != null || !path.Settings.OverridePublisher)) return null;

                // Where publishers have streams of their own, nobody may take over another one's viewers.
                if (isOther && path.Settings.PublisherSetsAccess) return null;
                if (isActive) after.Add(old.Relay.Disconnect);
            }

            source = new PathSource
            {
                Kind = question.Request.IsSecure ? StreamSourceKind.SecurePublisher : StreamSourceKind.Publisher,
                Relay = CreateRelay(path, description),
                Question = question,
                UserName = answer.UserName,
                ExpiresAt = answer.ExpiresAt,
                RemoteEndPoint = question.Request.RemoteEndPoint
            };
            SetGrant(path, access, after);
            path.Source = source;
        }

        Run(after);
        _ = ObserveAsync(path, source);
        return source;
    }

    /// <summary>Adds a stream of the application.</summary>
    /// <exception cref="InvalidOperationException">The path has a stream already.</exception>
    public void Add(string name, PathMatch match, LiveStream stream, ViewerAccess access)
    {
        List<Action> after = new List<Action>();
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(isClosed, typeof(VideoStreamServer));
            LivePath path = GetOrCreate(name, match);
            if (path.Source is { IsEnded: false }) throw new InvalidOperationException($"The path {name} has a stream already.");
            if (path.Source != null) Clear(path, after);
            SetGrant(path, access, after);
            path.Source = new PathSource { Kind = StreamSourceKind.Application, Own = stream };
            SetReady(path, path.Source, stream);
        }

        Run(after);
    }

    /// <summary>Ends the application's stream on a path, or a publisher's.</summary>
    /// <returns>False when there was none.</returns>
    public bool End(string name, bool onlyOwn)
    {
        List<Action> after = new List<Action>();
        lock (sync)
        {
            if (!paths.TryGetValue(name, out LivePath path) || path.Source == null || path.Source.Kind == StreamSourceKind.Fetched) return false;
            if (onlyOwn && path.Source.Own == null) return false;
            Clear(path, after);
            ForgetIfIdle(path);
        }

        Run(after);
        return true;
    }

    public bool EndSource(Guid id)
    {
        string name = null;
        lock (sync)
        {
            foreach (LivePath path in paths.Values)
            {
                if (path.Source?.Id == id) name = path.Name;
            }
        }

        return name != null && End(name, onlyOwn: false);
    }

    public bool DisconnectViewer(Guid id)
    {
        ViewerEntry found = null;
        lock (sync)
        {
            foreach (LivePath path in paths.Values)
            {
                foreach (ViewerEntry viewer in path.Viewers)
                {
                    if (viewer.Id == id) found = viewer;
                }
            }
        }

        found?.Disconnect();
        return found != null;
    }

    public List<StreamServerPath> GetPaths()
    {
        List<StreamServerPath> result = new List<StreamServerPath>();
        lock (sync)
        {
            foreach (LivePath path in paths.Values) result.Add(path.ToSnapshot());
            foreach (PathSettings single in settings.Paths.Single.Values)
            {
                if (!paths.ContainsKey(single.Name)) result.Add(new LivePath(single.Name, new PathMatch(single, [single.Name])).ToSnapshot());
            }
        }

        result.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return result;
    }

    public List<StreamServerViewer> GetViewers()
    {
        List<StreamServerViewer> result = new List<StreamServerViewer>();
        lock (sync)
        {
            foreach (LivePath path in paths.Values)
            {
                foreach (ViewerEntry viewer in path.Viewers) result.Add(viewer.ToSnapshot());
            }
        }

        result.Sort((a, b) => a.ConnectedAt.CompareTo(b.ConnectedAt));
        return result;
    }

    /// <summary>Takes other settings before the start.</summary>
    public void Prepare(ServerSettings newSettings)
    {
        lock (sync) settings = newSettings;
    }

    /// <summary>Goes over to new settings. What they do not change goes on undisturbed.</summary>
    public void Apply(ServerSettings newSettings, AccessControl access)
    {
        List<Action> after = new List<Action>();
        lock (sync)
        {
            settings = newSettings;
            foreach (LivePath path in new List<LivePath>(paths.Values))
            {
                PathMatch match = newSettings.Paths.Find(path.Name);
                if (match == null || NeedsRestart(path.Settings, match.Settings))
                {
                    StopFetching(path);
                    Clear(path, after);
                    foreach (ViewerEntry viewer in path.Viewers) after.Add(viewer.Disconnect);
                    if (match == null)
                    {
                        // Its last viewers still belong to it while they are leaving.
                        path.Ready.TrySetResult(null);
                        paths.Remove(path.Name);
                        continue;
                    }
                }

                path.Match = match;
                if (path.Source?.Question != null && !access.WouldStillAllow(path.Source.Question, null, false)) Clear(path, after);
                foreach (ViewerEntry viewer in path.Viewers)
                {
                    if (!access.WouldStillAllow(viewer.Question, path.Grant, viewer.Answer.IsLink)) after.Add(viewer.Disconnect);
                }

                ForgetIfIdle(path);
            }
        }

        Run(after);
        StartFetching();
    }

    /// <summary>Does what is due by the clock. The server calls it several times a second.</summary>
    public void Tick()
    {
        List<Action> after = new List<Action>();
        long now = Now;
        lock (sync)
        {
            foreach (LivePath path in new List<LivePath>(paths.Values))
            {
                if (path.Source != null && path.Source.IsEnded && (path.Source.Own != null || (path.HoldUntil != 0 && now >= path.HoldUntil))) Clear(path, after);
                if (path.Viewers.Count == 0 && path.WaitingCount == 0 && path.UnusedSince != 0 && now - path.UnusedSince >= path.Settings.CloseAfter.TotalMilliseconds)
                {
                    path.UnusedSince = 0;
                    if (path.Fetcher != null && path.Settings.OnDemand)
                    {
                        StopFetching(path);
                        Clear(path, after);
                    }

                    if (path.WasRequested)
                    {
                        path.WasRequested = false;
                        events.OnNoLongerNeeded(path.ToSnapshot());
                    }
                }

                if (settings.Options.AuthDisconnectOnExpiry) DisconnectExpired(path, after);
                ForgetIfIdle(path);
            }
        }

        Run(after);
    }

    /// <summary>Ends all streams.</summary>
    public void Close()
    {
        List<Action> after = new List<Action>();
        lock (sync)
        {
            isClosed = true;
            foreach (LivePath path in paths.Values)
            {
                StopFetching(path);
                Clear(path, after);
                path.Ready.TrySetResult(null);
                foreach (ViewerEntry viewer in path.Viewers) after.Add(viewer.Disconnect);
            }
        }

        Run(after);
    }

    private static long Now => Math.Max(1, Environment.TickCount64);

    private static void Run(List<Action> actions)
    {
        foreach (Action action in actions) action();
    }

    private static bool NeedsRestart(PathSettings old, PathSettings changed) => old != changed with
    {
        Name = old.Name,
        MaxReaders = old.MaxReaders,
        Fallback = old.Fallback,
        StartTimeout = old.StartTimeout,
        CloseAfter = old.CloseAfter,
        OverridePublisher = old.OverridePublisher
    };

    private void DisconnectExpired(LivePath path, List<Action> after)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach (ViewerEntry viewer in path.Viewers)
        {
            if (viewer.Answer.ExpiresAt <= now) after.Add(viewer.Disconnect);
        }

        if (path.Source?.ExpiresAt <= now) Clear(path, after);
    }

    private LivePath GetOrCreate(string name, PathMatch match)
    {
        if (paths.TryGetValue(name, out LivePath path)) return path;
        path = new LivePath(name, match);
        paths.Add(name, path);
        return path;
    }

    // Names that a client makes up must not stay in memory.
    private void ForgetIfIdle(LivePath path)
    {
        if (path.IsIdle && !path.WasRequested && paths.TryGetValue(path.Name, out LivePath known) && ReferenceEquals(known, path)) paths.Remove(path.Name);
    }

    private JoinResult TryEnter(LivePath path, AccessQuestion question, AccessAnswer answer, bool isHttp)
    {
        int most = settings.Options.MaxViewers;
        int mostHere = path.Settings.MaxReaders;
        if ((most > 0 && viewerCount >= most) || (mostHere > 0 && path.Viewers.Count >= mostHere)) return JoinResult.Full;

        // While its source is away, a stream is still open for those who are waiting for its return.
        LiveStream stream = path.Source?.Stream;
        if (stream == null || stream.IsCompleted) return null;
        ViewerEntry entry = new ViewerEntry(path, question, answer, isHttp, OnLeft);
        path.Viewers.Add(entry);
        path.UnusedSince = 0;
        viewerCount++;
        return new JoinResult { Stream = stream, Entry = entry };
    }

    private void OnLeft(ViewerEntry entry)
    {
        lock (sync)
        {
            LivePath path = entry.Path;
            if (!path.Viewers.Remove(entry)) return;
            viewerCount--;
            path.PastBytesSent += entry.BytesSent;
            if (path.Viewers.Count == 0) path.UnusedSince = Now;
            if (entry.IsWatching) events.OnLeft(entry.ToSnapshot());
            ForgetIfIdle(path);
        }
    }

    private void OnViewerConnected(object sender, StreamViewerEventArgs e)
    {
        if (e.Viewer.Tag is not ViewerEntry entry) return;
        lock (sync)
        {
            // The application may show the same stream in another server too.
            if (!entry.Path.Viewers.Contains(entry) || !paths.TryGetValue(entry.Path.Name, out LivePath path) || !ReferenceEquals(path, entry.Path)) return;
        }

        entry.Attach(e.Viewer);
        events.OnJoined(entry.ToSnapshot());
    }

    private LiveStreamRelay CreateRelay(LivePath path, LiveMediaDescription description)
    {
        LiveStreamOptions given = settings.Options.StreamOptions ?? new LiveStreamOptions();
        LiveStreamOptions options = new LiveStreamOptions
        {
            Name = path.Name,
            MinKeyFrameRequestInterval = given.MinKeyFrameRequestInterval,
            MaxViewerBacklog = given.MaxViewerBacklog,
            InterleaveDelay = given.InterleaveDelay,
            ViewerTimeout = settings.Options.WriteTimeout
        };
        return new LiveStreamRelay(description, options, path.Source?.Relay) { KeepStreamOpen = settings.Options.HoldViewers > TimeSpan.Zero };
    }

    // Viewers who came in under other conditions have to come in again.
    private void SetGrant(LivePath path, ViewerAccess access, List<Action> after)
    {
        AccessGrant old = path.Grant;
        bool isSame = access == null
            ? old == null
            : old != null && old.IsAnonymous == access.IsAnonymous && (access.IsAnonymous || old.Allows(access.UserName, access.Password));
        if (isSame) return;
        path.Grant = access == null ? null : new AccessGrant(access);
        foreach (ViewerEntry viewer in path.Viewers) after.Add(viewer.Disconnect);
    }

    private async Task ObserveAsync(LivePath path, PathSource source)
    {
        LiveStream stream = await source.Relay.WaitUntilReadyAsync(CancellationToken.None).ConfigureAwait(false);
        if (stream != null)
        {
            lock (sync)
            {
                if (ReferenceEquals(path.Source, source)) SetReady(path, source, stream);
            }
        }

        await source.Relay.Completion.ConfigureAwait(false);
        List<Action> after = new List<Action>();
        lock (sync)
        {
            if (ReferenceEquals(path.Source, source)) OnSourceEnded(path, source, after);
        }

        Run(after);
    }

    private void SetReady(LivePath path, PathSource source, LiveStream stream)
    {
        source.IsReady = true;
        source.ReadySince = DateTimeOffset.UtcNow;
        path.HoldUntil = 0;
        path.LastError = null;
        if (!ReferenceEquals(path.Observed, stream))
        {
            StopObserving(path);
            path.Observed = stream;
            stream.ViewerConnected += OnViewerConnected;
        }

        path.Ready.TrySetResult(stream);
        events.OnAvailable(path.ToSnapshot());
    }

    private void StopObserving(LivePath path)
    {
        if (path.Observed != null) path.Observed.ViewerConnected -= OnViewerConnected;
        path.Observed = null;
    }

    private void OnSourceEnded(LivePath path, PathSource source, List<Action> after)
    {
        bool isHeld = !source.Relay.WasEndedByPublisher && settings.Options.HoldViewers > TimeSpan.Zero && source.Stream is { IsCompleted: false };
        if (!isHeld)
        {
            Clear(path, after);
            ForgetIfIdle(path);
            return;
        }

        // A source that comes back without a picture does not begin the wait anew.
        if (path.HoldUntil == 0) path.HoldUntil = Now + (long)settings.Options.HoldViewers.TotalMilliseconds;
        Miss(path, source);
    }

    /// <summary>Tells once that the pictures have stopped.</summary>
    private void Miss(LivePath path, PathSource source)
    {
        if (path.Ready.Task.IsCompleted) path.Ready = LivePath.NewReady();
        if (!source.IsReady) return;
        source.IsReady = false;
        events.OnUnavailable(path.ToSnapshot());
    }

    /// <summary>Takes the source away and ends the stream for its viewers.</summary>
    private void Clear(LivePath path, List<Action> after)
    {
        PathSource source = path.Source;
        if (source == null) return;
        Miss(path, source);
        StopObserving(path);
        path.Source = null;
        path.Grant = null;
        path.HoldUntil = 0;
        if (source.Own != null)
        {
            // The stream belongs to the application, which may go on with it elsewhere.
            foreach (ViewerEntry viewer in path.Viewers) after.Add(viewer.Disconnect);
            return;
        }

        after.Add(source.Relay.Disconnect);
        after.Add(source.Relay.EndStream);
    }

    private void StartFetching(LivePath path, string query)
    {
        if (path.Fetcher != null) return;
        SourceFetcher fetcher = null;
        fetcher = new SourceFetcher(
            path.Match.Fill(path.Settings.Source, query),
            path.Settings,
            settings.Options.ReadTimeout,
            (description, receiver) => OnFetched(path, fetcher, description, receiver),
            problem => OnFetchFailed(path, fetcher, problem));
        path.Fetcher = fetcher;
        fetcher.Start();
    }

    private static void StopFetching(LivePath path)
    {
        path.Fetcher?.Stop();
        path.Fetcher = null;
    }

    private LiveStreamRelay OnFetched(LivePath path, SourceFetcher fetcher, LiveMediaDescription description, RtspReceiver receiver)
    {
        PathSource source;
        lock (sync)
        {
            if (!ReferenceEquals(path.Fetcher, fetcher)) return null;
            source = new PathSource
            {
                Kind = StreamSourceKind.Fetched,
                Relay = CreateRelay(path, description),
                Receiver = receiver,
                RemoteEndPoint = receiver.RemoteEndPoint
            };
            path.Source = source;
        }

        _ = ObserveAsync(path, source);
        return source.Relay;
    }

    private void OnFetchFailed(LivePath path, SourceFetcher fetcher, string problem)
    {
        lock (sync)
        {
            if (!ReferenceEquals(path.Fetcher, fetcher)) return;
            bool isNews = path.LastError != problem;
            path.LastError = problem;
            if (isNews) events.OnMessage(StreamServerMessageLevel.Error, $"{path.Name}: the stream cannot be fetched at the moment. {problem} The server keeps trying.");
        }
    }
}
