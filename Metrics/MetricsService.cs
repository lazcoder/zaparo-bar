using System.Windows.Threading;

namespace ZaparoBar.Metrics;

public readonly record struct MetricsSnapshot(
    double CpuTotalPercent,
    double[] CpuPerCorePercent,
    MemorySample Memory,
    NetworkSample Network,
    TemperatureSample Temperature,
    IReadOnlyList<DiskSample> Disks);

/// <summary>
/// The single sampler behind every view. One timer, one set of counters: the
/// widget and the detail window read the same snapshot instead of each paying
/// for its own.
/// </summary>
public sealed class MetricsService : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly CpuMonitor _cpu = new();
    private readonly NetworkMonitor _network = new();
    private readonly TemperatureReader _temperature = new();
    // A default DispatcherTimer ticks at Background priority, which a busy
    // machine starves — exactly the machine this app exists for. The samples
    // must land on time or the history graphs lie about their own time axis.
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Normal);

    private TemperatureSample _lastTemperature;
    private IReadOnlyList<DiskSample> _lastDisks = [];
    private int _tick;

    public MetricsService()
    {
        _timer.Interval = Interval;
        _timer.Tick += (_, _) => Sample();
        _timer.Start();
    }

    /// <summary>Raised on the UI thread once per tick.</summary>
    public event EventHandler<MetricsSnapshot>? Updated;

    public int CoreCount => _cpu.CoreCount;

    private void Sample()
    {
        (double total, double[] perCore) = _cpu.Sample();

        // Temperature moves slowly and costs a WMI round trip either way.
        if (_tick % 5 == 0) _lastTemperature = _temperature.Read();

        // Free space moves slower still — a drive does not fill between two seconds - and every
        // read touches every volume, so this one is deliberately rare.
        if (_tick % 30 == 0) _lastDisks = DiskMonitor.Sample();

        _tick++;

        Updated?.Invoke(this, new MetricsSnapshot(
            total, perCore, MemoryMonitor.Sample(), _network.Sample(), _lastTemperature, _lastDisks));
    }

    public void Dispose()
    {
        _timer.Stop();
        _cpu.Dispose();
    }
}
