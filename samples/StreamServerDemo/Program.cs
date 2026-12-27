using System;
using System.IO;
using CodeBrix.VideoEncoding.StreamServer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StreamServerDemo;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Another place for the settings: --settings /etc/streamserver.yml, or the environment variable "settings".
string settingsPath = Path.GetFullPath(builder.Configuration["settings"] ?? "streamserver.yml");
string newPassword;
VideoStreamServer server;
try
{
    server = new VideoStreamServer(SettingsFolder.LoadOrCreate(settingsPath, out newPassword));
}
catch (StreamServerSettingsException e)
{
    Console.Error.WriteLine($"{settingsPath}: {e.Message}");
    return 1;
}

builder.Services.AddSingleton(server);
builder.Services.AddHostedService(services => new StreamServerService(server, settingsPath, services.GetRequiredService<ILogger<StreamServerService>>()));

WebApplication app = builder.Build();
app.MapLiveStreams("/live");
app.MapStreamControlApi("/api");
app.MapGet("/", () => "The stream server is running.");

if (newPassword != null)
{
    app.Logger.LogInformation("New settings are in {Path}.", settingsPath);
    Console.WriteLine($"Publish with the user name \"camera\" and the password \"{newPassword}\". It is shown only this once, and stands in the settings.");
}

await app.RunAsync();
return 0;
