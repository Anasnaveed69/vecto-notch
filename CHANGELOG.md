# Changelog

All notable changes to Vecto Notch are listed here. Versions follow [Semantic Versioning](https://semver.org).

## [1.2.0] - 2026-12-28

### Added

- **Wi-Fi list** in the control center: networks in range with their name and signal. Join one, type its password, or disconnect
- **Bluetooth list**: paired devices with their name, type and battery level. Connect and disconnect headphones and speakers with a click
- **Sound output list**: click the speaker name to choose where sound plays
- The Wi-Fi and Bluetooth tiles show the name of the network or device. The round icon switches; the rest of the tile, a long press or a right-click opens the list
- Programs you pin to the Windows taskbar appear in the dock too, including apps from the Microsoft Store. Taking one off the dock keeps it off
- **Bot eyes** in the closed notch. They follow the mouse, blink, smile when you point at them, wink when you leave, are happy about the charger, look tired when the PC works hard, sad when the battery is low, and fall asleep when nobody is there. Turn them off in the settings
- **Turn off completely** in the settings and the tray menu: brings back the Windows taskbar and lock screen, and Vecto Notch no longer starts with Windows. **Quit for now** only ends it until the next sign-in
- The battery widget and the dock show whether the battery is charging, plugged in without charging, or in use
- Bluetooth headphones show their name and battery in the notch when they connect. This can be turned off in the settings

### Changed

- **Start with Windows** opens the dock right at sign-in instead of up to half a minute later, and the taskbar is hidden before it is seen. It is a task of the Windows scheduler now, so it no longer appears in the start-up list of the Windows Task Manager. Switch it in the settings of Vecto Notch
- Bluetooth speakers are called by the name of the device instead of just "Headphones"
- Messages in the closed notch are as wide as their text, so long ones are no longer cut off

### Fixed

- A message in the closed notch could stay there after the volume was changed
- Clicking the dock just as an icon appeared or disappeared could open its neighbour
- An unanswered "End?" in the task manager could end the program at the next click, long after it was asked
- Changing the minutes of a running timer stopped it
- Lyrics in the closed notch did not move while the music visualizer was off, and could miss the first line
- The calendar and the month widget failed in languages with one-letter day names, such as Japanese
- The water counter started again from zero after a restart in regions with another calendar

## [1.1.0] - 2026-12-27

### Added

- Drop programs, shortcuts and folders onto the dock to pin them. The icons make room to show where the new one will go, and the original file stays where it is
- Drag icons in the dock to change their order. Dragging a running program among the pinned ones pins it

## [1.0.1] - 2026-12-27

### Changed

- Programs with a colourful logo on black, such as Antigravity, get a larger tile and a much larger logo in the dock. They looked small beside white icons and faded into the dark glass

### Fixed

- `build.bat` keeps its Windows line endings when the source is downloaded as a ZIP file

## [1.0.0] - 2026-12-27

First public release.

### Added

- **Notch** with 13 pages: home, music, task manager, performance, control center, weather, prayer times and water, calendar and to-do list, clipboard history, file shelf, timer, notes and settings
- **Dock** with rounded icons, magnification, live window previews and seven live panels. It can replace the Windows taskbar
- **Desktop widgets** in liquid glass: clock, date, weather, prayer, music, water, tasks, month, battery, system, notes and photos
- **Lock view** with a glass clock, weather, prayer time, music and battery
- Optional month and prayer times on the Windows lock screen picture
- Optional synced lyrics

### Known limits

- Tested on Windows 10 22H2 with one screen
- The program is not code-signed, so SmartScreen may warn on first start

[1.2.0]: https://github.com/Anasnaveed69/vecto-notch/releases/tag/v1.2.0
[1.1.0]: https://github.com/Anasnaveed69/vecto-notch/releases/tag/v1.1.0
[1.0.1]: https://github.com/Anasnaveed69/vecto-notch/releases/tag/v1.0.1
[1.0.0]: https://github.com/Anasnaveed69/vecto-notch/releases/tag/v1.0.0
