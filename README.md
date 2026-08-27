# Zaparo Bar

A strip that sits along the bottom of your screen and shows what your PC is doing —
CPU, memory, temperature, network speed, how full your drives are — plus the small
tools you reach for all day: a screenshot key, text-off-the-screen, clipboard
history, and buttons for anything you drag onto it.

It docks like the taskbar does, so maximised windows stop above it and nothing
ever covers it.

## Install

1. Download `ZaparoBar.exe` from [Releases](../../releases)
2. Put it wherever you like and double-click it

That's it — no installer, no .NET to install first. Windows may warn you the file
is from an unknown publisher; that's because the app isn't code-signed. Click
**More info → Run anyway**.

To have it start with Windows: right-click the strip → **Start with Windows**.

## What's on the strip

**Left side — things you press**

| | |
| --- | --- |
| Drive tiles | How full each disk is. Click one to open it in Explorer. |
| CMD / PS | A shell in your home folder. Right-click either for **Run as administrator**. |
| Tunnel | Runs a script of your own (see Settings). Off until you set one. |
| Shot | Screenshot. Same as `F8`. |
| OCR | Copy text out of anything on screen. Same as `F9`. |
| Clip | The last 30 things you copied. Same as `Ctrl+Shift+V`. |
| your own | Drag any program, folder or file onto the strip to pin it here. |

**Right side — things you read**

CPU, memory, temperature and network, each with a small live graph. Click a
number to hide or show its graph. Colours mean something: amber is "watch this",
red is "this is the problem".

Temperature only appears if [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
is running — Windows won't give a real reading without it.

## Keys

| Key | What it does |
| --- | --- |
| `F8` | Drag a box — or press Enter for the whole screen — and it's saved as a PNG |
| `F9` | Drag a box, and whatever text is in it goes to your clipboard |
| `Ctrl`+`Shift`+`V` | Your clipboard history, right at the mouse |

These work anywhere in Windows, not just on the strip. If another app already owns
one of these keys, the strip says so when it starts rather than silently doing
nothing.

## Screenshots

`F8` saves a PNG to `Pictures\Zaparo Bar` (changeable in Settings) and puts its
path on your clipboard, ready to paste.

If you also fill in a server and a folder in Settings, every capture is copied
there with `scp` and you get **both** paths on the clipboard — handy when you're
working with something that can read files on that server but not on your PC.
It uses your own `scp` and your own SSH keys; no password or key is stored here.

## Text from the screen (`F9`)

Windows' own recogniser reads the text — the same one behind the Snipping Tool —
so nothing leaves your machine.

One thing matters: **pick the right language** in right-click → **OCR language**.
An English-only recogniser doesn't fail on Turkish or German letters, it quietly
turns them into the closest English-looking letter and hands you confident,
wrong text.

## Clipboard history

The last 30 things you copied, text only, **kept in memory and never written to
disk**. Closing the strip forgets all of it. A clipboard history is a list of
passwords and half-written messages; the safest way not to leak one is not to have
a file.

## Settings

Right-click the strip → **Settings**. Turn off any readout or button you don't
use, choose where screenshots go, set a server for them, point the Tunnel button
at a script.

Changes appear on the strip as you make them, so you can see what you're doing.
**Cancel** puts everything back the way it was.

Your settings live in `%APPDATA%\Zaparo Bar\settings.json`.

## Requirements

Windows 10 version 2004 (build 19041) or newer, 64-bit. It's light on purpose —
about 2.5% of one core of a 2011 laptop CPU and ~110 MB of memory while updating
once a second. A monitor that costs what it measures is worthless.

## Building it yourself

```
dotnet build -c Release
```

Needs the .NET 10 SDK. There isn't a single NuGet package in the project — WPF,
Windows Forms and the Windows SDK projection carry the whole thing.

For the release build:

```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## Why it's built this way

The interesting decisions — why the temperature reading is usually missing, why
the graphs plot against time instead of sample count, why the strip follows the
taskbar's theme rather than the app theme — are in
[docs/design-notes.md](docs/design-notes.md).

## Licence

MIT. See [LICENSE](LICENSE).
