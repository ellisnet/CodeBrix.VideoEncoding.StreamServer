using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Talks to the login service, the key server or another stream server.</summary>
internal sealed class ServiceClient : IDisposable
{
    private const int MaxBodyBytes = 1024 * 1024;

    private readonly HttpClient client;

    public ServiceClient(string fingerprint, TimeSpan timeout)
    {
        SocketsHttpHandler handler = new SocketsHttpHandler
        {
            // A redirect could lead a login somewhere else.
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };
        if (fingerprint != null)
        {
            byte[] expected = ParseFingerprint(fingerprint);
            handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                certificate != null && CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(HashAlgorithmName.SHA256), expected);
        }

        client = new HttpClient(handler) { Timeout = timeout, MaxResponseContentBufferSize = MaxBodyBytes };
    }

    /// <exception cref="FormatException">It is not a SHA-256 fingerprint.</exception>
    public static byte[] ParseFingerprint(string text)
    {
        try
        {
            byte[] bytes = Convert.FromHexString(text.Replace(":", string.Empty, StringComparison.Ordinal).Trim());
            if (bytes.Length == SHA256.HashSizeInBytes) return bytes;
        }
        catch (FormatException)
        {
            // Said below.
        }

        throw new FormatException("A SHA-256 fingerprint is expected here: 64 hexadecimal digits, with or without colons.");
    }

    public Task<(int Status, string Body)> GetAsync(string address, CancellationToken cancellationToken, string authorization = null)
    {
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, address);
        if (authorization != null) request.Headers.TryAddWithoutValidation("Authorization", authorization);
        return SendAsync(request, cancellationToken);
    }

    public Task<(int Status, string Body)> PostJsonAsync(string address, byte[] json, CancellationToken cancellationToken)
    {
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new ByteArrayContent(json) };
        request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        return SendAsync(request, cancellationToken);
    }

    public void Dispose() => client.Dispose();

    /// <exception cref="IOException">The server cannot be reached, or takes too long.</exception>
    private async Task<(int Status, string Body)> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        {
            try
            {
                using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
                byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                return ((int)response.StatusCode, Encoding.UTF8.GetString(body));
            }
            catch (HttpRequestException e)
            {
                throw new IOException(e.InnerException == null ? e.Message : $"{e.Message} {e.InnerException.Message}", e);
            }
            catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
            {
                throw new IOException("There was no answer in time.", e);
            }
        }
    }
}
