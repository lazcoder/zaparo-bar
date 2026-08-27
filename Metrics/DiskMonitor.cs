using System.IO;

namespace ZaparoBar.Metrics;

/// <summary>One fixed drive, as the strip shows it: its letter and how full it is.</summary>
public readonly record struct DiskSample(string Letter, double UsedPercent, ulong FreeBytes, ulong TotalBytes);

/// <summary>
/// How full each fixed drive is. The numbers come from the volume's own free-space call, which
/// the filesystem already keeps — no scan, no WMI round trip, so it is cheap enough to read on a
/// timer. Removable and network drives are left out: a card reader with no card, or a share that
/// is down, answers slowly or not at all.
/// </summary>
public static class DiskMonitor
{
    /// <summary>
    /// A drive can be listed and still be unreadable — a BitLocker volume before it is unlocked
    /// is the usual one — so each is read on its own and a failure drops just that drive.
    /// </summary>
    public static IReadOnlyList<DiskSample> Sample()
    {
        var samples = new List<DiskSample>();

        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;

                long total = drive.TotalSize;
                if (total <= 0) continue;

                long free = drive.TotalFreeSpace;
                samples.Add(new DiskSample(
                    drive.Name.TrimEnd('\\'),
                    (total - free) * 100.0 / total,
                    (ulong)free,
                    (ulong)total));
            }
            catch (IOException)
            {
                // The drive answered that it cannot answer. Nothing to show for it.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return samples;
    }

    /// <summary>A full disk is the failure being watched for, so the grades sit high.</summary>
    public static LoadLevel Grade(double usedPercent) =>
        usedPercent >= 95 ? LoadLevel.Hot
        : usedPercent >= 85 ? LoadLevel.Warm
        : LoadLevel.Normal;
}
