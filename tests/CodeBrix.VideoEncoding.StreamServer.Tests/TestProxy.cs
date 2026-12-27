using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>Passes connections on, and can break them off as a failing network does: without a goodbye.</summary>
internal sealed class TestProxy : IDisposable
{
    private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
    private readonly List<TcpClient> connections = new List<TcpClient>();
    private readonly IPEndPoint target;

    public TestProxy(IPEndPoint target)
    {
        this.target = target;
        listener.Start();
        _ = AcceptAsync();
    }

    public IPEndPoint EndPoint => (IPEndPoint)listener.LocalEndpoint;

    public void Cut()
    {
        lock (connections)
        {
            foreach (TcpClient connection in connections)
            {
                connection.LingerState = new LingerOption(true, 0);
                connection.Close();
            }

            connections.Clear();
        }
    }

    public void Dispose()
    {
        listener.Stop();
        Cut();
    }

    private static async Task CopyAsync(TcpClient from, TcpClient to)
    {
        try
        {
            await from.GetStream().CopyToAsync(to.GetStream());
            to.Client.Shutdown(SocketShutdown.Send);
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // Cut.
        }
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                TcpClient client = await listener.AcceptTcpClientAsync();
                TcpClient server = new TcpClient();
                await server.ConnectAsync(target);
                lock (connections)
                {
                    connections.Add(client);
                    connections.Add(server);
                }

                _ = CopyAsync(client, server);
                _ = CopyAsync(server, client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            // The end.
        }
    }
}
