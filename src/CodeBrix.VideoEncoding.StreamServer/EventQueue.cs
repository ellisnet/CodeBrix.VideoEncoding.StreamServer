using System;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>
/// Runs the application's event handlers one after the other, in the order in which things happened, and away from the work
/// of the server: a slow handler delays the next events, but no pictures.
/// </summary>
internal sealed class EventQueue
{
    private readonly Channel<Action> actions = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task running;

    public EventQueue()
    {
        running = Task.Run(RunAsync);
    }

    public void Add(Action action) => actions.Writer.TryWrite(action);

    /// <summary>Lets the handlers finish that are due, for a limited time.</summary>
    public async Task CompleteAsync(TimeSpan patience)
    {
        actions.Writer.TryComplete();
        try
        {
            await running.WaitAsync(patience).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // A handler does not return, perhaps because it waits for this call. It may go on by itself.
        }
    }

    private async Task RunAsync()
    {
        await foreach (Action action in actions.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                action();
            }
            catch (Exception)
            {
                // The mistake of a handler is not a reason to stop telling the others.
            }
        }
    }
}
