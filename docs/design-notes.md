# Design notes

Why Zaparo Bar is built the way it is: the readings it trusts, the ones it refuses
to show, and the handful of things that were wrong before they were right.

## Reading text off the screen

`F9` is the one feature here with a wrong answer that looks right. An
English-only recogniser has no ç, ş, ğ or dotless ı in its character model, so it
does not fail on them — it silently maps each onto the nearest ASCII shape and
returns confident, plausible, wrong text. Picking the right recogniser language is
the entire fix; no amount of preprocessing recovers a glyph the model cannot
produce. Hence the **OCR language** submenu, and hence the choice being
remembered rather than asked for again.

Windows' own engine does the recognition — the one behind the Snipping Tool's
text actions — so there is nothing to install beyond a language, and nothing
leaves the machine.

Two things happen to the pixels before the engine sees them. They are doubled in
size, because 9 pt console text recognises badly at native resolution, and
flattened to a luminance-weighted grey, so coloured text on a coloured background
collapses to real contrast rather than two similar mid-greys.

The documented bridge from a GDI+ bitmap to a WinRT one encodes a PNG and decodes
it again. Both sides are 32-bit blue-green-red-alpha in memory, so this copies the
pixels instead — on this machine, the difference between a capture that feels
instant and one that does not. The one trap is alpha: `CopyFromScreen` is not
required to produce a sane alpha channel, and the recogniser is handed
premultiplied pixels, where a zero alpha means a transparent — that is, blank —
image. The grey-conversion matrix forces alpha to 1 on the way through.

## The clipboard history

The last 30 things copied, text only, in memory only. Nothing is written to disk
and closing the strip forgets the lot: a clipboard history is a list of passwords,
tokens and half-written messages, and the cheapest way not to leak one is not to
have a file.

Windows delivers the updates to a *clipboard format listener*, which is the modern
replacement for the viewer chain — no cooperation from other apps, and nothing to
repair when one of them exits without unhooking.

Picking an old entry deliberately does **not** move it to the top. The list stays
a record of what was copied, in the order it was copied, so an entry is where it
was last time rather than where the last pick left it.

## Why a docked strip and not a taskbar toolbar

The strip is an *application desktop toolbar* (`SHAppBarMessage`). The shell
reserves that band of screen: maximised windows stop short of it, and nothing
covers it.

It is two lines tall, and each reading is a small tile — what it is above what it
says. One row of same-sized text was legible but wasted the height, and the height
is what makes the graphs worth drawing at all.

Putting the readouts *inside* the taskbar is no longer possible for anyone.
That mechanism was deskbands — COM shell extensions loaded into Explorer —
deprecated in Windows 10 and removed outright in Windows 11. An AppBar is the
supported replacement, and it is what Explorer's own toolbars used.

## Colour

Every graded reading carries its own thresholds, because a number nobody can
grade at a glance is decoration on a strip this small.

| Reading | Amber | Red |
| --- | --- | --- |
| CPU, total and per core | 70% | 90% |
| Memory | 75% | 90% |
| Temperature | 75 °C | 85 °C |

Memory turns amber at 75% because past roughly 85% Windows starts paging, and on
a slow disk that is felt immediately. Silicon tolerates the high eighties, but a
CPU sitting there is throttling — losing exactly the speed the strip is being
watched for.

Download and upload are not graded; nothing about a byte rate is good or bad, so
the two carry fixed, distinct colours and mean only direction.

The colours themselves are the system's own Fluent semantic brushes, so they
follow the theme and the accent rather than a palette of ours.

## Where the numbers come from

| Reading | Source | Why this one |
| --- | --- | --- |
| CPU, total and per core | `NtQuerySystemInformation`, processor time deltas | `PerformanceCounter` looks its counters up by *localised display name* and breaks on a non-English Windows |
| Memory | `GlobalMemoryStatusEx` | The same figure Task Manager shows as "in use" |
| Network | Per-adapter byte counters, loopback and tunnel adapters excluded | Enumerating adapters is expensive, so the adapter list is cached for 15 s while the counters behind it are read live |
| Temperature | LibreHardwareMonitor's WMI sensors, if it is running | See below |

Temperature is the one reading that is usually not there, and that is on purpose.

The obvious source is the ACPI thermal zone (`MSAcpi_ThermalZoneTemperature`).
Windows hands it only to an elevated process — and having paid that price, this
machine then answers **80.1 °C forever**: the identical figure while the CPU went
from 17% to 68%. That is a BIOS constant, not a sensor. Asking for administrator
rights to receive a number that never changes is worse than showing nothing, so
the source was removed rather than kept behind a warning.

What is left is LibreHardwareMonitor (or OpenHardwareMonitor), which publishes
real per-core sensors over WMI and needs no elevation. If one is running the
reading appears; if not it is hidden, rather than shown as a permanent dash.
Zaparo Bar looks once — a monitor tool is started deliberately, rarely mid-session —
and does not keep probing WMI for an answer that is not coming.

## Two details that were wrong before they were right

**The history graphs plot against elapsed time, not sample count.** A
`DispatcherTimer` at the default Background priority gets starved on a loaded
machine — measured here at roughly one tick every 2.6 s under a Gradle build.
The timer now runs at Normal priority, but the graphs no longer depend on that:
each point carries its own timestamp, so a delayed sample shows up as a gap
instead of quietly stretching the time axis. That axis is least trustworthy
exactly when the machine is busy, which is when you are looking at it.

**The strip follows the taskbar's theme, not the app theme.** Windows themes
apps and the shell separately, and both settings are real: light apps under a
dark taskbar is a supported combination. A window docked against the taskbar
belongs to the shell side of that split — following the app setting produced a
white bar sitting under a black taskbar, which reads as a bug.

Everything else is the system's own Fluent theme, accent colour included.
