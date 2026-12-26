# Contributing to Vecto Notch

Thank you for helping. Small, focused changes are the easiest to review.

## Report a problem

Open an [issue](https://github.com/Anasnaveed69/vecto-notch/issues) and include your Windows version, what you did, what you expected and what happened. If the file `%APPDATA%\VectoNotch\error.log` exists, add the part that fits. Look through it first and remove anything private, such as folder names.

## Build and run

Run `build.bat`. No other tools are needed. More options for `build.ps1`:

| Option | Result |
|---|---|
| `-Bench` | `dist\VectoNotch.Bench.exe`, which writes animation frame times to `%TEMP%\vecto-bench.txt` |
| `-Preview` | Draws the pictures in `docs\` again, with sample data only |

## Where things are

| Folder | Content |
|---|---|
| `src/Core` | Windows calls, settings, animation, JSON |
| `src/Services` | Data: processes, sound, media, weather, prayer times, taskbar |
| `src/UI` | Notch, dock, widgets, lock view and glass drawing |
| `src/Pages` | One file for each page of the notch |
| `tools` | Scripts for the icon, the shader and the README pictures |

## Rules of the code

- **C# 5 only.** The compiler inside Windows does not know newer syntax such as `?.`, `$""` or `nameof`.
- **No packages.** The project must build on a plain Windows PC.
- **Idle means idle.** Nothing may run while nothing moves. Animations go through `Ticker`, which stops by itself.
- **Never block the interface.** Slow work belongs on another thread.
- **Private by default.** New online features must be optional and be listed in the README.

Please try your change with the dock on and off, and with the *Glass* and *Black* looks, before you open a pull request.
