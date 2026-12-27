using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>Watches a stream over RTSP and counts the pictures.</summary>
internal sealed class TestViewer : IAsyncDisposable
{
    private readonly CancellationTokenSource leaving = new CancellationTokenSource();
    private readonly RtspReceiver receiver;
    private int pictures;
    private long lastTime = -1;

    private TestViewer(RtspReceiver receiver)
    {
        this.receiver = receiver;
    }

    public int Pictures => Volatile.Read(ref pictures);

    /// <summary>Whether the time ever went backwards.</summary>
    public bool WentBack { get; private set; }

    /// <summary>Ends when the stream does, or with the error that ended it.</summary>
    public Task Watching { get; private set; }

    public static async Task<TestViewer> WatchAsync(string address, string userName = null, string password = null, string fingerprint = null, bool udp = false)
    {
        TestViewer viewer = new TestViewer(new RtspReceiver(address, new RtspReceiverOptions
        {
            UserName = userName, Password = password, ServerCertificateFingerprint = fingerprint, UseUdp = udp, ReceiveTimeout = Wait.Limit
        }));
        try
        {
            await Wait.For(viewer.receiver.ConnectAsync(TestContext.Current.CancellationToken));
        }
        catch
        {
            await viewer.receiver.DisposeAsync();
            throw;
        }

        viewer.Watching = viewer.RunAsync();
        return viewer;
    }

    public async Task SeeAsync(int more = 5)
    {
        int wanted = Pictures + more;
        await Wait.Until(() => Pictures >= wanted || Watching.IsCompleted, "more pictures");
        if (Pictures < wanted) throw new InvalidOperationException("The stream has ended.");
    }

    public async ValueTask DisposeAsync()
    {
        leaving.Cancel();
        await Watching;
        await receiver.DisposeAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            await receiver.ReceiveAsync(
                packet =>
                {
                    if (!packet.IsVideo) return;
                    if (packet.Time.Ticks < lastTime) WentBack = true;
                    lastTime = packet.Time.Ticks;
                    Interlocked.Increment(ref pictures);
                },
                leaving.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or RtspConnectionException or IOException)
        {
            // The end is what the tests look at, not its reason.
        }
    }
}
