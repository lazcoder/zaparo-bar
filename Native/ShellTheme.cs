using System.Windows;
using Microsoft.Win32;

namespace ZaparoBar.Native;

/// <summary>
/// Which theme the shell is wearing. Windows themes apps and the shell separately, and both
/// settings are real — light apps under a dark taskbar is a supported combination. Every window
/// of this app belongs to the shell side of that split: the strip is docked against the taskbar,
/// and a settings window that opens white in front of a black strip reads as a different program.
/// </summary>
public static class ShellTheme
{
    public static ThemeMode Current
    {
        get
        {
            object? value = Registry.GetValue(
                @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme",
                1);

            return value is int light && light == 0 ? ThemeMode.Dark : ThemeMode.Light;
        }
    }
}
