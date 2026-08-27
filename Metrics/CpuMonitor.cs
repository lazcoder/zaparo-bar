using System.Runtime.InteropServices;
using ZaparoBar.Native;

namespace ZaparoBar.Metrics;

/// <summary>
/// Total and per-core CPU load, read straight from the kernel's processor time
/// counters. Deliberately not PerformanceCounter: those are looked up by
/// localised display name and break on a non-English Windows.
/// </summary>
public sealed class CpuMonitor : IDisposable
{
    private readonly int _coreCount = Environment.ProcessorCount;
    private readonly int _entrySize =
        Marshal.SizeOf<NativeMethods.SystemProcessorPerformanceInformation>();

    private readonly IntPtr _buffer;
    private readonly int _bufferSize;

    private long[] _lastIdle;
    private long[] _lastTotal;

    public CpuMonitor()
    {
        _bufferSize = _entrySize * _coreCount;
        _buffer = Marshal.AllocHGlobal(_bufferSize);
        _lastIdle = new long[_coreCount];
        _lastTotal = new long[_coreCount];

        // Prime the deltas so the first real sample is not measured against zero.
        Sample();
    }

    public int CoreCount => _coreCount;

    /// <summary>Total load in percent, plus one percentage per logical core.</summary>
    public (double Total, double[] PerCore) Sample()
    {
        var perCore = new double[_coreCount];

        int status = NativeMethods.NtQuerySystemInformation(
            NativeMethods.SystemProcessorPerformanceInformationClass,
            _buffer, _bufferSize, out _);

        if (status != 0)
        {
            return (0, perCore);
        }

        long idleDelta = 0;
        long totalDelta = 0;

        for (int i = 0; i < _coreCount; i++)
        {
            var entry = Marshal.PtrToStructure<NativeMethods.SystemProcessorPerformanceInformation>(
                _buffer + (i * _entrySize));

            long idle = entry.IdleTime;
            long total = entry.KernelTime + entry.UserTime; // KernelTime includes idle

            long dIdle = idle - _lastIdle[i];
            long dTotal = total - _lastTotal[i];

            _lastIdle[i] = idle;
            _lastTotal[i] = total;

            perCore[i] = dTotal > 0
                ? Math.Clamp((1.0 - ((double)dIdle / dTotal)) * 100.0, 0, 100)
                : 0;

            idleDelta += dIdle;
            totalDelta += dTotal;
        }

        double totalLoad = totalDelta > 0
            ? Math.Clamp((1.0 - ((double)idleDelta / totalDelta)) * 100.0, 0, 100)
            : 0;

        return (totalLoad, perCore);
    }

    public void Dispose() => Marshal.FreeHGlobal(_buffer);
}
