using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace StreamServerDemo;

/// <summary>
/// Passes web requests on to the stream server. Everything about logins, paths and limits happens there; copy this file into
/// your own application.
/// </summary>
internal static class StreamServerEndpoints
{
    private const int MaxBodyBytes = 1024 * 1024;

    /// <summary>Streams at <c>{prefix}/{path}</c>, for players and for the video element of a web page.</summary>
    public static void MapLiveStreams(this IEndpointRouteBuilder routes, string prefix) => routes.MapMethods(
        prefix + "/{**path}",
        [HttpMethods.Get, HttpMethods.Head],
        (HttpContext context, VideoStreamServer server, string path) =>
            AnswerAsync(context, (request, gone) => server.AnswerWatchAsync(request, path ?? string.Empty, gone)));

    /// <summary>The control API at <c>{prefix}/v3/...</c>.</summary>
    public static void MapStreamControlApi(this IEndpointRouteBuilder routes, string prefix) => routes.MapMethods(
        prefix + "/{**path}",
        [HttpMethods.Get, HttpMethods.Head, HttpMethods.Post, HttpMethods.Patch, HttpMethods.Delete],
        (HttpContext context, VideoStreamServer server, string path) =>
            AnswerAsync(context, (request, gone) => server.AnswerApiAsync(request, path ?? string.Empty, gone)));

    private static async Task AnswerAsync(HttpContext context, Func<LiveServerRequest, CancellationToken, Task<LiveServerReply>> answer)
    {
        // A viewer can stay for days. When the application stops, it must not wait for them.
        IHostApplicationLifetime application = context.RequestServices.GetRequiredService<IHostApplicationLifetime>();
        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, application.ApplicationStopping);
        try
        {
            LiveServerRequest request = await ReadAsync(context, ending.Token);
            LiveServerReply reply = await answer(request, ending.Token);
            context.Response.StatusCode = reply.StatusCode;
            foreach (KeyValuePair<string, string> header in reply.Headers) context.Response.Headers[header.Key] = header.Value;

            // The stream server has a time limit of its own for viewers who take nothing.
            if (reply.Stream != null && context.Features.Get<IHttpMinResponseDataRateFeature>() is { } rate) rate.MinDataRate = null;
            context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            await reply.WriteBodyAsync(request, context.Response.Body, ending.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException or (IOException and not BadHttpRequestException))
        {
            // The viewer has gone, or takes nothing any more.
            context.Abort();
        }
    }

    private static async Task<LiveServerRequest> ReadAsync(HttpContext context, CancellationToken cancellationToken)
    {
        HttpRequest given = context.Request;
        Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues> header in given.Headers) headers[header.Key] = header.Value.ToString();
        using MemoryStream body = new MemoryStream();
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = MaxBodyBytes;
        await given.Body.CopyToAsync(body, cancellationToken);
        return new LiveServerRequest(
            given.Method,
            given.PathBase.Add(given.Path).Value,
            given.QueryString.Value,
            headers,
            body.ToArray(),
            new IPEndPoint(context.Connection.RemoteIpAddress ?? IPAddress.None, context.Connection.RemotePort),
            given.IsHttps);
    }
}
