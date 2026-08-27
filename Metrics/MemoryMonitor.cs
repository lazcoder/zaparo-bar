using ZaparoBar.Native;

namespace ZaparoBar.Metrics;

public readonly record struct MemorySample(ulong TotalBytes, ulong UsedBytes, double UsedPercent);

public static class MemoryMonitor
{
    public static MemorySample Sample()
    {
        var status = new NativeMethods.MemoryStatusEx();
        status.Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf(status);

        if (!NativeMethods.GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0)
        {
            return new MemorySample(0, 0, 0);
        }

        ulong used = status.TotalPhys - status.AvailPhys;
        return new MemorySample(status.TotalPhys, used, used * 100.0 / status.TotalPhys);
    }
}
