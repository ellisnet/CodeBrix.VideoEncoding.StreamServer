namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Whether RTSP is encrypted (setting <c>rtspEncryption</c>).</summary>
public enum StreamServerEncryption
{
    /// <summary>Only <c>rtsp://</c> (<c>no</c>).</summary>
    No = 0,

    /// <summary>Only <c>rtsps://</c> (<c>strict</c>).</summary>
    Strict = 1,

    /// <summary>Both, on two ports (<c>optional</c>).</summary>
    Optional = 2
}
