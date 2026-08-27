namespace ZaparoBar.Metrics;

public enum LoadLevel
{
    Normal,
    Warm,
    Hot
}

/// <summary>
/// Where "fine", "watch this" and "this is the problem" sit for each reading.
/// The thresholds are the point of the app: a number nobody can grade at a
/// glance is just decoration on a strip this small.
/// </summary>
public static class Thresholds
{
    /// <summary>Sustained load, not a spike: a busy machine is normal, a pinned one is not.</summary>
    public static LoadLevel Cpu(double percent) => Grade(percent, warm: 70, hot: 90);

    /// <summary>Past ~85% Windows starts paging, and on a slow disk that is felt immediately.</summary>
    public static LoadLevel Memory(double percent) => Grade(percent, warm: 75, hot: 90);

    /// <summary>
    /// The tethered connection tops out well below a wired one, so 2 MB/s down is already the
    /// whole pipe. Anything at or past this is red and stays red.
    /// </summary>
    public const double DownloadCeilingBytesPerSecond = 2048 * 1024;

    /// <summary>Upstream is the narrower half of the link, so its ceiling is a quarter of the other.</summary>
    public const double UploadCeilingBytesPerSecond = 512 * 1024;

    /// <summary>
    /// Where a rate sits between idle and its ceiling, as 0..1. Unlike CPU and memory this is
    /// graded continuously: a transfer has no "normal", only faster and slower, and the three
    /// steps would spend most of their time on the first one.
    /// </summary>
    public static double Saturation(double bytesPerSecond, double ceiling) =>
        ceiling <= 0 || !double.IsFinite(bytesPerSecond)
            ? 0
            : Math.Clamp(bytesPerSecond / ceiling, 0, 1);

    private static LoadLevel Grade(double value, double warm, double hot) =>
        value >= hot ? LoadLevel.Hot
        : value >= warm ? LoadLevel.Warm
        : LoadLevel.Normal;
}
