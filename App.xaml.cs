using System.Threading;
using System.Windows;
using ZaparoBar.Metrics;

namespace ZaparoBar;

public partial class App : Application
{
    private const string InstanceMutexName = @"Local\ZaparoBarSingleInstance";

    private MetricsService? _metrics;
    private Mutex? _instanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Two docked strips would stack on top of each other and each reserve
        // its own slice of the desktop, so only the first copy may run.
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            Shutdown();
            return;
        }

        // Before any window exists, so nothing is built in the wrong language and then swapped.
        ZaparoBar.Localization.Language.ApplySaved();

        // The widget is the app; closing the detail window must not end it.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _metrics = new MetricsService();
        new WidgetWindow(_metrics).Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _metrics?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
