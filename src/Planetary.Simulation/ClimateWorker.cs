using System.Threading.Channels;
using Planetary.Core;

namespace Planetary.Simulation;

// Bounded, single-owner climate solver. Rejected time remains caller-owned.
public sealed class ClimateWorker : IAsyncDisposable
{
    private readonly Channel<double> queue = Channel.CreateBounded<double>(new BoundedChannelOptions(2)
        { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly ClimateExperiment experiment;
    private readonly Task runner;
    private ClimateSnapshot published;
    private Exception? failure;
    private int pending, disposed;
    public ClimateWorker(ClimateSettings settings)
    {
        experiment = new ClimateExperiment(settings); published = experiment.Snapshot(); runner = Task.Run(Run);
    }
    public Exception? Failure => Volatile.Read(ref failure);
    public int Pending => Volatile.Read(ref pending);
    public ClimateSnapshot Snapshot()
    {
        var s = Volatile.Read(ref published);
        return s with { SurfaceKelvin = (double[])s.SurfaceKelvin.Clone(), AirKelvin = (double[])s.AirKelvin.Clone(),
            Vapour = (double[])s.Vapour.Clone(), Ice = (double[])s.Ice.Clone(), Liquid = (double[])s.Liquid.Clone(),
            Rain = (double[])s.Rain.Clone(), Evaporation = (double[])s.Evaporation.Clone() };
    }
    public bool TryAdvance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || seconds > 86400) throw new ArgumentOutOfRangeException(nameof(seconds));
        lock (queue)
        {
            if (disposed != 0 || Failure != null) return false;
            Interlocked.Increment(ref pending);
            if (queue.Writer.TryWrite(seconds)) return true;
            Interlocked.Decrement(ref pending); return false;
        }
    }
    private async Task Run()
    {
        await foreach (double dt in queue.Reader.ReadAllAsync())
        {
            try
            {
                if (failure == null) { experiment.Advance(dt); Volatile.Write(ref published, experiment.Snapshot()); }
            }
            catch (Exception error) { Volatile.Write(ref failure, error); }
            finally { Interlocked.Decrement(ref pending); }
        }
    }
    public async ValueTask DisposeAsync()
    {
        lock (queue) { disposed = 1; queue.Writer.TryComplete(); }
        await runner.ConfigureAwait(false);
    }
}
