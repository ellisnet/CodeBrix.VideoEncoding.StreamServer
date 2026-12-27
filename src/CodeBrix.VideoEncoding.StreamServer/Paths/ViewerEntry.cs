using System;
using System.Net;
using System.Threading;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>A place for one viewer, from being let in to leaving. Core disposes it when the connection ends.</summary>
internal sealed class ViewerEntry : IDisposable
{
    private readonly object sync = new object();
    private readonly Action<ViewerEntry> onLeft;

    private StreamViewer viewer;
    private bool isCancelled;
    private int left;

    public ViewerEntry(LivePath path, AccessQuestion question, AccessAnswer answer, bool isHttp, Action<ViewerEntry> onLeft)
    {
        Path = path;
        Question = question;
        Answer = answer;
        RemoteEndPoint = new IPEndPoint(question.Address, question.Request.RemoteEndPoint.Port);
        Protocol = (isHttp ? "http" : "rtsp") + (question.Request.IsSecure ? "s" : string.Empty);
        this.onLeft = onLeft;
    }

    public Guid Id { get; } = Guid.NewGuid();

    public DateTimeOffset Since { get; } = DateTimeOffset.UtcNow;

    public LivePath Path { get; }

    public AccessQuestion Question { get; }

    public AccessAnswer Answer { get; }

    public IPEndPoint RemoteEndPoint { get; }

    public string Protocol { get; }

    /// <summary>Whether pictures are being sent, as opposed to a player that has only asked so far.</summary>
    public bool IsWatching => Volatile.Read(ref viewer) != null;

    public long BytesSent => Volatile.Read(ref viewer)?.BytesSent ?? 0;

    public void Attach(StreamViewer watching)
    {
        bool cancel;
        lock (sync)
        {
            Volatile.Write(ref viewer, watching);
            cancel = isCancelled;
        }

        if (cancel) watching.Disconnect();
    }

    public void Disconnect()
    {
        StreamViewer watching;
        lock (sync)
        {
            isCancelled = true;
            watching = viewer;
        }

        if (watching == null) return;
        watching.Disconnect();

        // The connection may take a moment to close; the place is free at once.
        Dispose();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref left, 1) == 0) onLeft(this);
    }

    public StreamServerViewer ToSnapshot() => new StreamServerViewer
    {
        Id = Id,
        Path = Path.Name,
        Protocol = Protocol,
        UserName = Answer.UserName,
        RemoteEndPoint = RemoteEndPoint,
        UserAgent = Question.Request.UserAgent,
        ConnectedAt = Since,
        ExpiresAt = Answer.ExpiresAt,
        BytesSent = BytesSent,
        SkipCount = Volatile.Read(ref viewer)?.SkipCount ?? 0,
        Query = Question.Request.Query
    };
}
