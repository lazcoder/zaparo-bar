namespace ZaparoBar.Metrics;

public enum TemperatureStatus
{
    Available,
    NotSupported
}

public readonly record struct TemperatureSample(TemperatureStatus Status, double Celsius)
{
    /// <summary>
    /// Thresholds for a laptop CPU package. Silicon tolerates the high eighties,
    /// but a machine sitting there is throttling and losing the speed it is
    /// being watched for — which is the whole reason the reading is on screen.
    /// </summary>
    public LoadLevel Level => Celsius switch
    {
        >= 85 => LoadLevel.Hot,
        >= 75 => LoadLevel.Warm,
        _ => LoadLevel.Normal
    };
}

/// <summary>
/// CPU temperature from a running LibreHardwareMonitor or OpenHardwareMonitor,
/// read over WMI through late-bound COM so the app needs no NuGet package for
/// System.Management. Nothing running means no reading, and the strip hides it.
/// <para>
/// The obvious other source, the ACPI thermal zone (<c>MSAcpi_ThermalZoneTemperature</c>),
/// is deliberately not used. It demands an elevated process, and on this machine
/// it then answers 80.1 °C forever — the same figure while the CPU went from 17%
/// to 68%, which is a BIOS constant rather than a sensor. Asking the user to run
/// as administrator to receive a number that never changes is worse than showing
/// nothing.
/// </para>
/// </summary>
public sealed class TemperatureReader
{
    private static readonly string[] Namespaces =
        [@"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor"];

    private bool _giveUp;

    public TemperatureSample Read()
    {
        // A monitor tool is started deliberately and rarely mid-session, so one
        // failed look is enough; retrying every few seconds costs more than the
        // reading is worth on a slow machine.
        if (_giveUp) return new TemperatureSample(TemperatureStatus.NotSupported, 0);

        foreach (string wmiNamespace in Namespaces)
        {
            try
            {
                object[] values = Query(
                    wmiNamespace,
                    "SELECT Value FROM Sensor WHERE SensorType='Temperature' AND Name LIKE '%CPU%'",
                    "Value");

                if (values.Length == 0) continue;

                double celsius = values.Max(Convert.ToDouble);
                if (celsius is > 0 and < 150)
                {
                    return new TemperatureSample(TemperatureStatus.Available, celsius);
                }
            }
            catch
            {
                // An absent namespace just means that tool is not running.
            }
        }

        _giveUp = true;
        return new TemperatureSample(TemperatureStatus.NotSupported, 0);
    }

    private static object[] Query(string wmiNamespace, string wql, string property)
    {
        Type? locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
        if (locatorType is null) return [];

        dynamic? locator = Activator.CreateInstance(locatorType);
        if (locator is null) return [];

        dynamic service = locator.ConnectServer(".", wmiNamespace);
        dynamic results = service.ExecQuery(wql);

        var values = new List<object>();
        int count = (int)results.Count;
        for (int i = 0; i < count; i++)
        {
            dynamic item = results.ItemIndex(i);
            object? value = item.Properties_.Item(property).Value;
            if (value is not null) values.Add(value);
        }

        return values.ToArray();
    }
}
