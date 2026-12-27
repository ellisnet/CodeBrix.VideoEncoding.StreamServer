namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>What somebody wants to do, as used in permissions. The names in a settings file are the same in lower case.</summary>
public enum StreamServerAction
{
    /// <summary>Send a stream in.</summary>
    Publish = 0,

    /// <summary>Watch a stream.</summary>
    Read = 1,

    /// <summary>Watch recordings. Understood in settings and tokens; this server has no recordings.</summary>
    Playback = 2,

    /// <summary>Use the control API, and with it everything the server can do.</summary>
    Api = 3,

    /// <summary>Ask how busy the server is.</summary>
    Metrics = 4,

    /// <summary>Read performance reports. Understood in settings and tokens; this server has none.</summary>
    Pprof = 5,

    /// <summary>Use the web pages. Understood in settings and tokens; this server has none.</summary>
    Ui = 6
}
