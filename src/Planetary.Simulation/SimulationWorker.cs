using System.Threading.Channels;

namespace Planetary.Simulation;

// Single owner of mutable solver state. Commands are bounded and never silently dropped.
// No game objects, synchronization context or engine API may enter this class.
public sealed class SimulationWorker : IAsyncDisposable
{
    private readonly Channel<Command> commands;
    private readonly Task runner;
    private LayerExperiment experiment;
    private LayerSnapshot published;
    private LayerCheckpoint checkpoint;
    private Exception? failure;
    private int pending;
    private double requestedSeconds;
    private int disposed;
    private sealed record Command(double Seconds, TaskCompletionSource<LayerSnapshot> Completion);

    public SimulationWorker(LayerExperiment experiment, int capacity = 4)
    {
        if (capacity is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.experiment = experiment;
        published = experiment.Snapshot();
        checkpoint = experiment.Checkpoint();
        requestedSeconds = published.Seconds;
        commands = Channel.CreateBounded<Command>(new BoundedChannelOptions(capacity)
        { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait });
        runner = Task.Run(Run);
    }

    // A fresh copy prevents callers (including UI) from mutating the published snapshot.
    public LayerSnapshot Snapshot()
    {
        var s = Volatile.Read(ref published);
        return s with { Values = (double[])s.Values.Clone(), East = (double[])s.East.Clone(), North = (double[])s.North.Clone() };
    }
    public int PendingCommands => Volatile.Read(ref pending);
    public double LagSeconds => Math.Max(0, Volatile.Read(ref requestedSeconds) - Volatile.Read(ref published).Seconds);
    public Exception? Failure => Volatile.Read(ref failure);
    public LayerCheckpoint Checkpoint()
    {
        var saved = Volatile.Read(ref checkpoint);
        return saved with { State = (double[])saved.State.Clone() };
    }

    // False means the caller must retry later and retain its unsubmitted physical time.
    // No waiting for a solver step on the game thread.
    public bool TryAdvance(double seconds, out Task<LayerSnapshot>? completion)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || seconds > 86400)
            throw new ArgumentOutOfRangeException(nameof(seconds));
        var source = new TaskCompletionSource<LayerSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (commands)
        {
            if (Volatile.Read(ref disposed) != 0 || failure != null)
            { completion = null; return false; }
            Interlocked.Increment(ref pending);
            if (!commands.Writer.TryWrite(new(seconds, source)))
            { Interlocked.Decrement(ref pending); completion = null; return false; }
            requestedSeconds += seconds;
        }
        completion = source.Task;
        return true;
    }

    private async Task Run()
    {
        await foreach (var command in commands.Reader.ReadAllAsync())
        {
            try
            {
                if (failure != null) throw new InvalidOperationException("Simulation worker failed.", failure);
                experiment.Advance(command.Seconds);
                var next = experiment.Snapshot();
                Volatile.Write(ref checkpoint, experiment.Checkpoint());
                Volatile.Write(ref published, next);
                command.Completion.TrySetResult(Snapshot());
            }
            catch (Exception error)
            {
                Volatile.Write(ref failure, error);
                command.Completion.TrySetException(error);
            }
            finally { Interlocked.Decrement(ref pending); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (commands)
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) commands.Writer.TryComplete();
        }
        // Drain accepted work before shutdown; rejected work remains caller-owned.
        await runner.ConfigureAwait(false);
    }
}
