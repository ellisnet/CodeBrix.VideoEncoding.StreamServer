using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.StreamServer;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace StreamServerDemo;

/// <summary>Starts and stops the stream server with the application, logs what it says, and watches its settings file.</summary>
internal sealed class StreamServerService : BackgroundService
{
    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(2);

    private readonly VideoStreamServer server;
    private readonly string settingsPath;
    private readonly ILogger<StreamServerService> logger;

    public StreamServerService(VideoStreamServer server, string settingsPath, ILogger<StreamServerService> logger)
    {
        this.server = server;
        this.settingsPath = settingsPath;
        this.logger = logger;
        server.Message += (_, e) => logger.Log(
            e.Level switch { StreamServerMessageLevel.Error => LogLevel.Error, StreamServerMessageLevel.Warning => LogLevel.Warning, _ => LogLevel.Information },
            "{Text}",
            e.Text);
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // Before the web server opens its ports, so that a port in use stops the application at once.
        await server.StartAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await server.StopAsync();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Looking at the time of the file works everywhere, also in containers, where change notifications often do not.
        DateTime known = File.GetLastWriteTimeUtc(settingsPath);
        using PeriodicTimer timer = new PeriodicTimer(LookInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            DateTime now = File.GetLastWriteTimeUtc(settingsPath);
            if (now == known) continue;
            known = now;
            try
            {
                await server.ReloadAsync(StreamServerOptions.Load(settingsPath), stoppingToken);
                logger.LogInformation("The changed settings are in use.");
            }
            catch (Exception e) when (e is StreamServerSettingsException or IOException)
            {
                logger.LogError("The changed settings cannot be used, the old ones stay: {Problem}", e.Message);
            }
        }
    }
}
