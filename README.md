<div align="center">

<img src="assets/logo.png" width="104" alt="Vecto Notch logo">

# Vecto Notch

**A task manager, dock, desktop widgets and lock view for Windows, in liquid glass.**

Free, open source, and one small file.

[![Build](https://github.com/Anasnaveed69/vecto-notch/actions/workflows/build.yml/badge.svg)](https://github.com/Anasnaveed69/vecto-notch/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/Anasnaveed69/vecto-notch?label=release&color=5aa2ff)](https://github.com/Anasnaveed69/vecto-notch/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-4fd69c)](LICENSE)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-2467e8)

[**Download**](https://github.com/Anasnaveed69/vecto-notch/releases/latest/download/VectoNotch.exe) · [Features](#features) · [Getting started](#getting-started) · [Privacy](#privacy) · [Build it yourself](#build-it-yourself)

![Desktop widgets](docs/widgets.png)

</div>

Vecto Notch puts a small notch at the top of your screen. Point at it and it opens into a glass panel with your running programs, music, weather, controls and notes. When a window is underneath, the notch shrinks to a thin line, so browser tabs stay free.

## Features

### Dock

![The dock with live panels above the icons](docs/dock.png)

- Pinned and running programs with sharp, rounded icons, magnification and live window previews
- Panels above the icons: clock, music, CPU and memory, battery, weather, water and prayer times
- Can replace the Windows taskbar, which comes back when you quit

### Notch

| Home | Task manager |
|---|---|
| ![Home page with music, weather clock, usage rings and quick actions](docs/home.png) | ![Task manager listing programs by CPU, memory and disk use](docs/tasks.png) |
| **Performance** | **Control center** |
| ![Graphs for CPU, memory, GPU, disk and network](docs/performance.png) | ![Wi-Fi, Bluetooth, brightness, sound and music controls](docs/control.png) |
| **Weather** | **Music** |
| ![Forecast by hour and by day](docs/weather.png) | ![Spinning record with synced lyrics](docs/music.png) |
| **Wi-Fi** | **Bluetooth** |
| ![Networks in range with their names](docs/wifi.png) | ![Paired devices with their names and battery](docs/bluetooth.png) |

The closed notch has two eyes that follow your mouse, blink, and show how the PC is doing: happy when you come near or plug in the charger, tired under heavy load, sad when the battery runs low.

There are also pages for prayer times and water, a calendar with a to-do list, clipboard history, a file shelf, a timer and stopwatch, and notes.

### Desktop widgets

Twelve widgets that stay behind your windows: clock, date, weather, prayer, music, water, tasks, month, battery, system, notes and photos. Their edges bend your wallpaper like real glass. Drag them anywhere and they line up with each other.

### Lock view

![Lock view with a glass clock](docs/lock.png)

A full-screen glass clock over your own lock screen picture. The first click or key locks Windows and opens the normal sign-in.

> [!IMPORTANT]
> The lock view is a display, not a lock of its own. When you leave your PC in a public place, press <kbd>Win</kbd> + <kbd>L</kbd>.

## Getting started

1. [Download `VectoNotch.exe`](https://github.com/Anasnaveed69/vecto-notch/releases/latest/download/VectoNotch.exe) and put it in a folder where it can stay.
2. Open it. There is nothing to install, and it does not need administrator rights.
3. Point at the notch at the top of the screen, then use the gear to turn on the dock and pick your widgets.

> [!NOTE]
> The file is not signed with a paid certificate, so Windows SmartScreen may show a warning the first time. Choose **More info**, then **Run anyway**. Every release lists a SHA-256 checksum, and is built from this source by GitHub Actions.

**Requirements:** Windows 10 or 11, 64-bit. Live glass needs Windows 10 version 2004 or newer. The .NET Framework 4.8 that it uses is already part of current Windows versions.

### Handy to know

| To do this | Do that |
|---|---|
| Open or close the notch | Point at it, or press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd> |
| Change the volume | Scroll over the closed notch |
| Keep files at hand | Drag them onto the notch |
| See Wi-Fi networks or Bluetooth devices | Open the control center and click the tile, or hold its round icon |
| Turn Wi-Fi or Bluetooth on or off | Click the round icon |
| Choose speakers or headphones | Click the speaker name in the control center |
| Add something to the dock | Drop a program, shortcut or folder on it, or right-click a running program and choose **Pin to dock** |
| | Or pin it to the Windows taskbar, for example from the Start menu |
| Change the order of the dock | Drag an icon to its new place |
| Unpin or close a program | Right-click its dock icon |
| Add or remove widgets | Click the purple dock button, or use the gear |
| Quit, or turn it off completely | Gear, **On and off**. Turning it off brings the Windows taskbar and lock screen back for good |
| See your widgets | Press <kbd>Win</kbd> + <kbd>D</kbd> |

## Light on your PC

Measured on a 2017 laptop (Intel Core i7-7820HQ, 60 Hz screen):

| | |
|---|---|
| Size of the program | about 445 KB |
| Processor use when idle | close to 0% |
| Opening the notch and changing pages, with glass | 58 to 59 frames per second |
| Memory, with dock and widgets | about 200 MB |

## Privacy

No account, no tracking, no ads. Your settings, notes and tasks stay in `%APPDATA%\VectoNotch`. Clipboard history is kept in memory only. A Wi-Fi password you type goes straight to Windows, which stores it; Vecto Notch does not keep it.

The app goes online in two cases:

| Feature | What is sent | Where |
|---|---|---|
| Weather, after you choose a city | The city you search for and its position | [open-meteo.com](https://open-meteo.com) |
| Synced lyrics, off by default | Song title and artist | [lrclib.net](https://lrclib.net) |

Prayer times are calculated on your PC and can differ from your local mosque by a few minutes.

## Build it yourself

Clone or download this repository and double-click `build.bat`. It uses the C# compiler that is already part of Windows, so you do not need Visual Studio or any download. The result is `dist\VectoNotch.exe`.

```powershell
git clone https://github.com/Anasnaveed69/vecto-notch.git
cd vecto-notch
.\build.bat
```

## Good to know

- Tested on Windows 10 22H2 with one screen. Reports from Windows 11 and from PCs with several screens are very welcome.
- While the Windows taskbar is hidden, so are the icons in its notification area. Right-click any dock icon to bring the taskbar back.
- If the app is ended by force, a small helper process puts the taskbar back.

**To remove it:** choose **Turn off completely** on the gear page, then delete `VectoNotch.exe` and the folder `%APPDATA%\VectoNotch`.

## Contributing

Bug reports, ideas and pull requests are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) first. For security problems, see [SECURITY.md](SECURITY.md).

## Credits

Inspired by [Aya Notch](https://ayasa.id/notch/). Vecto Notch is a separate project with its own code and is not connected to it. Weather data by [Open-Meteo](https://open-meteo.com), lyrics by [LRCLIB](https://lrclib.net).

Released under the [MIT License](LICENSE).
