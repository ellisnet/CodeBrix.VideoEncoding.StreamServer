namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>Where the stream of a path comes from.</summary>
internal enum PathKind
{
    /// <summary>Somebody sends it in.</summary>
    Publisher = 0,

    /// <summary>This server fetches it.</summary>
    Fetched = 1,

    /// <summary>Another server has it, and viewers are sent there.</summary>
    Redirect = 2
}
