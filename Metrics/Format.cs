using System.Globalization;

namespace ZaparoBar.Metrics;

public static class Format
{
    private static readonly string[] RateUnits = ["B/s", "KB/s", "MB/s", "GB/s"];
    private static readonly string[] SizeUnits = ["B", "KB", "MB", "GB", "TB"];

    public static string Rate(double bytesPerSecond) => Scale(bytesPerSecond, RateUnits);

    public static string Size(ulong bytes) => Scale(bytes, SizeUnits);

    public static string Percent(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private static string Scale(double value, string[] units)
    {
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        string format = unit == 0 || value >= 100 ? "0" : "0.0";
        return $"{value.ToString(format, CultureInfo.InvariantCulture)} {units[unit]}";
    }
}
