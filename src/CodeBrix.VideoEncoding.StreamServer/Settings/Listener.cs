using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>A port that the settings ask for.</summary>
internal sealed class Listener
{
    public Listener(ListenerKind kind, LiveServerOptions options, string signature)
    {
        Kind = kind;
        Options = options;
        Signature = signature;
    }

    public ListenerKind Kind { get; }

    public LiveServerOptions Options { get; }

    /// <summary>All that matters for this port in one text. While it stays the same, a reload leaves the port alone.</summary>
    public string Signature { get; }
}
