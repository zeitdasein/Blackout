# Blackout 1.7.0

**Darken a monitor without moving your windows.** Blackout runs in the Windows system tray. It covers one or all displays with a black window and keeps them connected to Windows. On monitors with DDC/CI, it can also reduce hardware brightness to the minimum.

<p align="center">
  <a href="docs/screenshots/displays.png"><img src="docs/screenshots/displays.png" width="32%" align="top" alt="Displays tab with the second monitor selected and the Dim screen button"></a>
  <a href="docs/screenshots/mini-peek.png"><img src="docs/screenshots/mini-peek.png" width="32%" align="top" alt="Mini Peek tab showing a large preview in the upper left corner"></a>
  <a href="docs/screenshots/night-mode.png"><img src="docs/screenshots/night-mode.png" width="32%" align="top" alt="Night Mode tab with a schedule, brightness for each monitor, warmth and white intensity"></a>
</p>

## Default shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl + Alt + M` | Darken the selected displays or restore them. |
| `Ctrl + Alt + P` | Hold to reveal the covered displays in place. |
| `Ctrl + Alt + Space` | Hold to preview the other desktop in a corner of your screen. |
| `Ctrl + Alt + N` | Toggle Night Mode. |

Click any shortcut in Blackout to change it.

## Controls

Use the tabs at the top to switch between **Displays**, **Mini Peek** and **Night Mode**. Press **Esc** on either options page to return to Displays. From Displays, **Esc** hides Blackout in the tray. The moon in the Night Mode tab turns amber while the profile is active.

- Select a monitor or choose **All displays**. The lavender outline shows your selection. If your display is disconnected, choose another display manually.
- Click **Dim screen** or press **Ctrl + Alt + M** to cover the selected display. Click **Restore screen** or press the shortcut again to restore it. Keep the shortcut in mind before covering every screen.
- **Lock cursor to active screen** is on by default. It keeps the pointer on the uncovered display. You can change this setting while the other screen is dark. Blackout skips the lock when all displays are covered.
- Hold **Ctrl + Alt + P** to peek. Release any key in the shortcut to return to blackout.
- To reassign any shortcut, click its keys, press a new combination, then select **Save**. Use **Esc** to cancel. If another app is using the toggle shortcut, assign a new one before starting a blackout.
- Close the window to keep Blackout in the system tray. Left-click its icon to reopen the panel. Right-click for a dark menu with **Open Blackout**, the current screen action, and **Quit Blackout**. Use the arrow keys to navigate, Enter to choose, and Esc to dismiss. The menu opens toward the available space and respects the Windows motion setting.

## Mini Peek

Open **Mini Peek** and set a corner, size and shortcut. The sample uses the built-in wallpapers to show the size and position without capturing the desktop. Hold **Ctrl + Alt + Space** to see a live view of the selected monitor on another display, preferably the primary one. It works with and without a blackout. When **All displays** is selected, the preview uses the first non-primary monitor. It needs one uncovered destination. It leaves focus, brightness and the cursor lock unchanged. Release any key to dismiss the preview.

During a covered preview, Windows excludes the curtain from screen capture. Screen sharing or recording tools may see the underlying desktop at that time. The app keeps the preview in memory only while held. Viewing through the curtain requires Windows 10 version 2004 or newer. Protected content can appear black. Borderless fullscreen works best for games.

## Night Mode

Open the **Night Mode** tab. Press **Ctrl + Alt + N** or use the switch to toggle the profile. Customize the shortcut by clicking its keycaps. The profile and schedule both start off.

- Set each display's night brightness individually. The defaults are 20% for the primary display and 10% for other displays. A blackout with hardware dimming takes priority. Restoring it returns to the current night level. Leaving Night Mode restores the earlier values.
- **Warmth** reduces the blue channel more than the green channel. **Soften whites** compresses the brightest part of each color channel. Zero disables each filter. Both work from the saved calibration. Avoid stacking multiple color utilities.
- **Keep game colors** skips both filters on the display occupied by the foreground fullscreen window, including a fullscreen video. Brightness still changes.
- **Schedule** uses local time and defaults to 23:00–07:00. Enter a time, use the arrows in 15-minute steps, or open the list. A manual early start lasts until the next end time. Turning the mode off early skips the rest of that period.
- Brightness and color changes run in a separate helper per monitor. HDR and drivers that reject color tables use an approximate transparent tint. If DDC/CI is unavailable, software dimming can approximate the desired brightness. The panel reports these fallbacks. They can be hidden behind exclusive fullscreen applications.

## Installation

[Build the installer](#build-and-test), then run `out\Blackout-Setup.exe` on Windows x64. The installer includes .NET 10 and installs Blackout under `%LOCALAPPDATA%\Programs\Blackout` for the current user. Allow about 170 MB of disk space. The installer is unsigned.

Enable **Start with Windows** to open Blackout in the system tray at sign-in. Your displays start uncovered. The startup entry is named Blackout under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. To uninstall, open **Settings → Apps → Installed apps → Blackout**.

Preferences and a local log are stored under `%LOCALAPPDATA%\Blackout`. Preferences persist across reinstallations. The app works offline.

## Cursor lock

Blackout releases its cursor lock while you hold the peek shortcut, when you restore the screen, and when you quit. If a game already restricts your cursor, that restriction takes priority. Once the game releases the cursor, Blackout can apply its own lock again. Peeking only releases Blackout's own restriction.

## Brightness

When **Lower brightness to 0%** is on, a helper process saves each display's brightness and restores it when you leave blackout or the main process exits. If a display loses its connection, Blackout checks for pending recovery at startup and when displays reconnect. It leaves manually changed brightness levels alone during recovery.

Some panels still emit a little light at minimum brightness. If DDC/CI is unavailable, the black window still works. Check the monitor's DDC/CI and HDR settings if brightness does not change. Hardware brightness changes can take a fraction of a second. Exclusive fullscreen games and system screens can appear above the black window.

## Appearance

The main window uses a dark translucent background on Windows 11 with Desktop Acrylic support. Windows controls transparency. On older versions, Blackout uses a solid dark background. The blackout itself stays opaque. Button feedback and switch motion follow the Windows animation preference when Blackout starts.

Below 200% Windows scaling, the app renders small groups of labels, icons and controls at twice their display resolution and scales them down for smoother edges. At 200% or higher, it uses the display's native pixel density.

## Build and test

Use Windows x64, a .NET SDK that supports .NET 10, and Inno Setup 7. Set `ISCC` to the compiler path if the compiler is outside `tools\Inno`. Run `.\build.cmd` to build the installer or `.\build.cmd offline` to reuse the local package cache.

The QA build stores settings separately. Use an interactive desktop with the original Acer and MSI setup and the .NET 10 Desktop Runtime. Results go to `qa\test.txt`. The installer excludes the test entry point.

- `.\qa\Blackout.exe --test basic` checks the interface, shortcuts, cursor lock with a simulated game, and small test windows.
- `--test still` runs the same checks with motion disabled in the test process. Both runs export interface previews at 100%, 125%, 150% and 200% against a neutral background.
- `--test type` captures the test window at native resolution with the switches on and off. It uses a neutral backdrop for repeatability and leaves the desktop contents out of the capture.
- `--test tray` checks menu layout, motion, dismissal and commands offscreen. With motion enabled, it saves frames to `qa\menu-frames` using the real menu over a sample taskbar. The `--test traylive` option also briefly shows the menu near the taskbar to test focus and keyboard navigation.
- `--test cursor` briefly covers the MSI and checks the Windows cursor bounds during blackout, peek, restore and exit. It leaves brightness alone. The cursor must be unrestricted. Use `--test waitcursor` to wait up to 55 seconds for another application to release it.
- `--test live` also tests hardware brightness.
- `--test probe` reads monitor levels and calibration and checks shortcut availability.
- `--test settings` checks the tabs, preview placement, schedule, filters, reassignment and saved levels without changing monitor settings.
- `--test mini` briefly covers the MSI, changes the color of a test window, and checks the preview on the Acer as well as window bounds, cursor and focus.
- `--test night` temporarily changes both monitors, checks color and DDC readback, simulates a foreground fullscreen window and verifies restoration.

The embedded [Inter 4.1](https://github.com/rsms/inter/releases/tag/v4.1) typefaces are distributed under the [SIL Open Font License 1.1](src/Assets/Inter/LICENSE.txt).
