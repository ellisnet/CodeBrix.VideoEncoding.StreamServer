using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.StreamServer.Access;
using CodeBrix.VideoEncoding.StreamServer.Control;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>
/// Chooses one of several servers with the same streams for the next viewer: one that answers, whose stream is in order, and
/// that has the most room. An application asks it before it hands out an address or a redirect.
/// </summary>
/// <remarks>
/// It asks the control API of each server, for which the user needs the permission <c>metrics</c>. Answers are kept for a
/// short time, so that many viewers at once cause few questions. All members can be used from any thread.
/// </remarks>
public sealed class StreamServerPicker : IDisposable
{
    private readonly object sync = new object();
    private readonly IReadOnlyList<StreamServerNode> nodes;
    private readonly ServiceClient client;
    private readonly TimeSpan keepFor;
    private readonly Dictionary<string, Round> rounds = new Dictionary<string, Round>(StringComparer.Ordinal);

    /// <summary>Creates a picker.</summary>
    /// <param name="nodes">The servers.</param>
    /// <param name="timeout">How long a server may take to answer before it counts as absent; null for 2 seconds.</param>
    /// <param name="keepFor">How long an answer is used; null for 2 seconds.</param>
    /// <exception cref="ArgumentException">There is no server, or one of them is null.</exception>
    public StreamServerPicker(IEnumerable<StreamServerNode> nodes, TimeSpan? timeout = null, TimeSpan? keepFor = null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        List<StreamServerNode> list = new List<StreamServerNode>(nodes);
        if (list.Count == 0 || list.Contains(null)) throw new ArgumentException("At least one server is needed, and none may be null.", nameof(nodes));
        TimeSpan patience = timeout ?? TimeSpan.FromSeconds(2);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(patience, TimeSpan.Zero, nameof(timeout));
        this.nodes = list;
        this.keepFor = keepFor ?? TimeSpan.FromSeconds(2);
        client = new ServiceClient(null, patience);
    }

    /// <summary>Chooses a server for one more viewer.</summary>
    /// <param name="path">The path that is to be watched.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>The server, or null when none has room and the stream in order.</returns>
    public async Task<StreamServerNode> PickAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string name = path.Trim('/');
        Round round;
        lock (sync)
        {
            if (!rounds.TryGetValue(name, out round) || round.IsOlderThan(keepFor))
            {
                // Paths that nobody asks for any more must not stay.
                foreach (KeyValuePair<string, Round> known in new List<KeyValuePair<string, Round>>(rounds))
                {
                    if (known.Value.IsOlderThan(keepFor)) rounds.Remove(known.Key);
                }

                round = new Round(AskAllAsync(name));
                rounds[name] = round;
            }
        }

        NodeState[] states = await round.States.WaitAsync(cancellationToken).ConfigureAwait(false);
        lock (sync)
        {
            NodeState best = null;
            foreach (NodeState state in states)
            {
                if (state.Room <= 0) continue;
                if (best == null || state.Rank > best.Rank || (state.Rank == best.Rank && IsBetter(state, best))) best = state;
            }

            // Counts at once, or everybody in this moment would be sent to the same one.
            if (best != null) best.Viewers++;
            return best?.Node;
        }
    }

    /// <summary>Releases the connections.</summary>
    public void Dispose() => client.Dispose();

    private static bool IsBetter(NodeState a, NodeState b) => a.Share != b.Share ? a.Share < b.Share : a.Viewers < b.Viewers;

    private async Task<NodeState[]> AskAllAsync(string path)
    {
        Task<NodeState>[] tasks = new Task<NodeState>[nodes.Count];
        for (int i = 0; i < tasks.Length; i++) tasks[i] = AskAsync(nodes[i], path);
        return await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private async Task<NodeState> AskAsync(StreamServerNode node, string path)
    {
        NodeState state = new NodeState(node);
        string authorization = node.UserName == null
            ? null
            : "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(node.UserName + ":" + node.Password));
        try
        {
            (int status, string body) = await client.GetAsync(
                string.Create(CultureInfo.InvariantCulture, $"{node.ApiAddress.TrimEnd('/')}/{ControlApi.StatusPath}?path={Uri.EscapeDataString(path)}"),
                CancellationToken.None,
                authorization).ConfigureAwait(false);
            if (status == 200) state.Read(body);
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // A server that does not answer sensibly gets no viewers.
        }

        return state;
    }

    /// <summary>The answers of all servers about one path.</summary>
    private sealed class Round
    {
        private readonly long askedAt = Environment.TickCount64;

        public Round(Task<NodeState[]> states)
        {
            States = states;
        }

        public Task<NodeState[]> States { get; }

        public bool IsOlderThan(TimeSpan age) => States.IsCompleted && Environment.TickCount64 - askedAt >= age.TotalMilliseconds;
    }

    /// <summary>How one server is doing.</summary>
    private sealed class NodeState
    {
        private int limit;
        private int pathViewers;
        private int pathLimit;
        private int counted;
        private bool isUsable;

        public NodeState(StreamServerNode node)
        {
            Node = node;
        }

        public StreamServerNode Node { get; }

        public int Viewers { get; set; }

        /// <summary>2 when the stream is there now, 1 when the server would have to fetch it first.</summary>
        public int Rank { get; private set; }

        /// <summary>How full it is, from 0 to 1; one without a limit counts as empty.</summary>
        public double Share => limit == 0 ? 0 : (double)Viewers / limit;

        public int Room
        {
            get
            {
                if (!isUsable) return 0;
                int room = limit == 0 ? int.MaxValue : limit - Viewers;
                return pathLimit == 0 ? room : Math.Min(room, pathLimit - pathViewers - (Viewers - counted));
            }
        }

        public void Read(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            JsonElement path = root.GetProperty("path");
            Viewers = counted = root.GetProperty("viewers").GetInt32();
            limit = root.GetProperty("maxViewers").GetInt32();
            pathViewers = path.GetProperty("viewers").GetInt32();
            pathLimit = path.GetProperty("maxViewers").GetInt32();
            Rank = path.GetProperty("available").GetBoolean() ? 2 : 1;
            isUsable = root.GetProperty("running").GetBoolean() && path.GetProperty("configured").GetBoolean() && !path.GetProperty("failing").GetBoolean();
        }
    }
}
