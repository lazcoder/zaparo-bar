using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using ZaparoBar.Settings;

namespace ZaparoBar.Shortcuts;

/// <summary>Opens a console beside the readouts — the shell, or the phone tunnel.</summary>
public static class Launcher
{
    /// <summary>Where a shell should land: the user's own directory, never the app's.</summary>
    private static string HomeDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static void OpenCommandPrompt(bool asAdministrator = false) =>
        Start("cmd.exe", HomeDirectory, asAdministrator);

    public static void OpenPowerShell(bool asAdministrator = false) =>
        Start("powershell.exe", HomeDirectory, asAdministrator);

    /// <summary>
    /// Runs whichever script Settings points at. There is no bundled one: what a tunnel connects
    /// to is a fact about somebody's own server, not about this app.
    /// </summary>
    public static void OpenAdbTunnel()
    {
        string script = AppSettings.Current.TunnelScriptPath.Trim();

        if (script.Length == 0 || !File.Exists(script))
        {
            System.Windows.MessageBox.Show(
                script.Length == 0
                    ? "No tunnel script is set. Point Settings at a .bat or .cmd file to run it from here."
                    : $"The tunnel script was not found at {script}.",
                "Zaparo Bar", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Start(script, Path.GetDirectoryName(script)!);
    }

    /// <summary>Opens a path in Explorer — the drive tiles' one click.</summary>
    public static void OpenFolder(string path) => Start(path, HomeDirectory);

    /// <summary>
    /// Runs a pinned shortcut the way double-clicking it would: the shell decides what a .lnk,
    /// a .bat, a folder or a document each mean.
    /// </summary>
    public static void OpenPath(string path) =>
        Start(path, Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? HomeDirectory);

    /// <summary>Explorer, with the item already selected.</summary>
    public static void RevealInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception)
        {
            // Explorer not answering is not worth a dialog over a convenience.
        }
    }

    private static void Start(string fileName, string workingDirectory, bool asAdministrator = false)
    {
        try
        {
            // UseShellExecute gives each of these its own console window, which is what a
            // shell is for; the batch file's own window is also the tunnel's off switch.
            // "runas" is the same elevation the shell menu performs, UAC prompt included.
            Process.Start(new ProcessStartInfo(fileName)
            {
                WorkingDirectory = workingDirectory,
                UseShellExecute = true,
                Verb = asAdministrator ? "runas" : string.Empty
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // The UAC prompt was dismissed. That is an answer, not a failure worth a dialog.
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Could not start {Path.GetFileName(fileName)}.\n\n{ex.Message}",
                "Zaparo Bar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
