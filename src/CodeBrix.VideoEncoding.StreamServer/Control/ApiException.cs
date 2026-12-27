using System;

namespace CodeBrix.VideoEncoding.StreamServer.Control;

/// <summary>Ends a request to the control API with an error.</summary>
internal sealed class ApiException : Exception
{
    public ApiException(int statusCode, string message)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }
}
