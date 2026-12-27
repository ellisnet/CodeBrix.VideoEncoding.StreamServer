using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>Fetches a stream from another server, and does so again whenever the connection has ended.</summary>
internal sealed class SourceFetcher
{
    private static readonly TimeSpan FirstPause = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource stopping = new CancellationTokenSource();
    private readonly string address;
    private readonly PathSettings settings;
    private readonly TimeSpan timeout;
    private readonly Func<LiveMediaDescription, RtspReceiver, LiveStreamRelay> onConnected;
    private readonly Action<string> onFailed;

    private int isStarted;

    /// <param name="address">The complete address.</param>
    /// <param name="settings">How to fetch it.</param>
    /// <param name="timeout">How long the other server may be silent.</param>
    /// <param name="onConnected">Makes the relay for a new connection; null means stop.</param>
    /// <param name="onFailed">Takes the reason why a connection failed or ended.</param>
    public SourceFetcher(
        string address,
        PathSettings settings,
        TimeSpan timeout,
        Func<LiveMediaDescription, RtspReceiver, LiveStreamRelay> onConnected,
        Action<string> onFailed)
    {
        this.address = address;
        this.settings = settings;
        this.timeout = timeout;
        this.onConnected = onConnected;
        this.onFailed = onFailed;
    }

    public Task Completion { get; private set; } = Task.CompletedTask;

    public void Start()
    {
        if (Interlocked.Exchange(ref isStarted, 1) == 0) Completion = Task.Run(RunAsync);
    }

    /// <summary>Ends it soon, without waiting. The source is not disposed: without a timer it holds nothing.</summary>
    public void Stop() => stopping.CancelAfter(TimeSpan.Zero);

    private async Task RunAsync()
    {
        CancellationToken token = stopping.Token;
        TimeSpan pause = FirstPause;
        while (!token.IsCancellationRequested)
        {
            LiveStreamRelay relay = null;
            string problem;
            try
            {
                await using RtspReceiver receiver = new RtspReceiver(address, new RtspReceiverOptions
                {
                    UseUdp = settings.SourceOverUdp,
                    ServerCertificateFingerprint = settings.SourceFingerprint,
                    ConnectTimeout = timeout,
                    ReceiveTimeout = timeout
                });
                LiveMediaDescription description = await receiver.ConnectAsync(token).ConfigureAwait(false);
                relay = onConnected(description, receiver);
                if (relay == null) return;
                await receiver.ReceiveAsync(
                    packet =>
                    {
                        relay.Write(packet);
                        pause = FirstPause;
                    },
                    token).ConfigureAwait(false);
                problem = "The other server has ended the stream.";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e) when (e is RtspConnectionException or IOException or SocketException or NotSupportedException or OperationCanceledException or ArgumentException or FormatException)
            {
                problem = e.Message;
            }
            finally
            {
                relay?.Complete();
            }

            onFailed(problem);
            try
            {
                await Task.Delay(pause, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            pause = pause * 2 < LongestPause ? pause * 2 : LongestPause;
        }
    }
}
