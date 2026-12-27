namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>How important a message of the server is.</summary>
public enum StreamServerMessageLevel
{
    /// <summary>Ordinary business: somebody came or went.</summary>
    Information = 0,

    /// <summary>Something should be looked at, for example a refused login or an open setting.</summary>
    Warning = 1,

    /// <summary>Something does not work, for example a source that cannot be reached.</summary>
    Error = 2
}
