using System;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoProcessing.Core.Encoding;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>A live stream that goes on by itself: 50 made-up pictures a second, with a key frame every tenth, and sound.</summary>
internal sealed class TestSource : IAsyncDisposable
{
    private readonly CancellationTokenSource stopping = new CancellationTokenSource();
    private readonly Task running;

    public TestSource(int width = 320, int height = 180)
    {
        byte[] head = new byte[19];
        "OpusHead"u8.CopyTo(head);
        head[8] = 1;
        head[9] = 1;
        head[12] = 0x80;
        head[13] = 0xBB;
        Stream = new LiveStream(new LiveStreamOptions { Width = width, Height = height, OpusHeader = head });
        running = Task.Run(() => RunAsync(width, height));
    }

    public LiveStream Stream { get; }

    public async ValueTask DisposeAsync()
    {
        stopping.Cancel();
        await running;
        Stream.Dispose();
    }

    private async Task RunAsync(int width, int height)
    {
        using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        for (int i = 0; ; i++)
        {
            bool isKeyFrame = i % 10 == 0;
            byte[] data = new byte[400];
            data[0] = (byte)(isKeyFrame ? 0 : 1);
            if (isKeyFrame) new byte[] { 0x9D, 0x01, 0x2A, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8) }.CopyTo(data, 3);
            BitConverter.TryWriteBytes(data.AsSpan(20), i);
            TimeSpan time = TimeSpan.FromMilliseconds(20 * i);
            Stream.WriteVideo(new EncodedVideoPacket(data, TimeSpan.Zero, i, isKeyFrame), time);

            // One frame of 20 ms.
            Stream.WriteAudio(new byte[] { 31 << 3, (byte)i, 7, 7 }, time);
            try
            {
                await timer.WaitForNextTickAsync(stopping.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
