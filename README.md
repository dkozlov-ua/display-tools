# Display tools

<img src="src/DisplayTools/app_icon.png" alt="App icon" height="64">

A small Windows tray app that fixes washed-out SDR content in Windows HDR mode, and dims and switches displays, each
with its own settings, from a panel by the clock.

With HDR on, Windows shows SDR content (the desktop, browsers, most videos and games) through the sRGB curve, while
it was made for a display with a gamma of about 2.2: dark areas turn into a grey haze. Display tools puts the right
curve back through the display's gamma ramp.

Display tools is based on and inspired by [Gloam](https://github.com/halideworks/gloam): see
[Based on Gloam](#based-on-gloam).

- **Gamma**, for each display: *2.2* for everyday use, or *2.4* for video in a dark room.
- **Brightness**, for each display: 10–100 %, a straight dim of everything on it in software, HDR highlights included.
- **Profiles**, kept across restarts:
  - **Normal**: each display's own gamma and brightness, HDR on.
  - **Media**: the same with overrides on top, a gamma, a brightness or both, on every display or on one, HDR on.
  - **SDR**: each display's own gamma and brightness, HDR off.

  HDR is switched on every display that supports it, only when Display tools starts and when you switch profiles, so
  HDR switched by hand (Win+Alt+B or Settings) stays as you left it until then.
- **Scripts** can switch profiles: `DisplayTools.exe --profile-set media` (see
  [Switching profiles from scripts](#switching-profiles-from-scripts)).
- **Keeps the correction on**: it is applied again when displays change, when the PC wakes, when the screens turn on, and
  within 10 seconds of a game or a driver resetting it.
- **Tray icon**: in colour for Normal, with a play badge for Media, grey for SDR. A click opens the panel; a right-click
  opens a menu with the profiles and Exit.
- **Updates**: **Check for updates** looks for a newer release here; **Update to X.Y.Z** downloads its setup, checks it
  against the SHA-256 GitHub lists for it and runs it, which updates the app and starts it again. Nothing is checked
  unless you ask.
- **Local**: no account and no telemetry.

## Requirements

- Windows 10 or 11 (x64)
- An HDR display for the gamma fix; brightness and gamma work on SDR displays too

The .NET runtime comes with the setup.

## Install

Download `DisplayTools-X.Y.Z-setup.exe` from [Releases](https://github.com/dkozlov-ua/display-tools/releases) and run
it. It installs into `%LOCALAPPDATA%\Programs\DisplayTools` without administrator rights, with a *Display tools* Start
menu shortcut. Running a newer setup, or **Update** in the app, updates that folder in place; uninstall it from
Settings → Apps → *Installed apps*. The setup isn't signed, so SmartScreen may ask you to confirm (*More info* → *Run
anyway*).

**Coming from Gloam**: the setup asks you to exit Gloam, because the two would overwrite each other's correction. On
its first start, Display tools copies Gloam's settings and takes over its *Start with Windows*. Then uninstall Gloam
from Settings → Apps → *Installed apps*.

## Usage

- Click the tray icon to open the panel; click it again, press Esc or click elsewhere to close it. Every change applies
  and is saved at once. Starting Display tools again from the Start menu opens the panel too.
- **Display**: with several displays, pick one from the list first. The refresh button finds the displays again and
  applies the correction to each.
- **Media profile**: tick *Gamma* or *Brightness* to override the display's own value; *Applies to* limits Media to
  one display.
- Settings and the log are in `%LOCALAPPDATA%\DisplayTools` (`settings.json`, `app.log`). An uninstall leaves them.
- The bug button exports diagnostics: a zip in `%LOCALAPPDATA%\DisplayTools\Diagnostics` with the log, the settings
  and the state of the displays, without your Windows user name.
- On an SDR display, 10–20 % brightness can come out brighter than asked: Windows refuses gamma ramps that far from
  neutral, and Display tools applies the closest one it accepts.
- Colour settings in the NVIDIA, AMD or Intel control panel add up with the correction. If colours look wrong after a
  driver update, check there first.

### Switching profiles from scripts

```powershell
DisplayTools.exe --profile-set media    # Media
DisplayTools.exe --profile-set sdr      # HDR off
DisplayTools.exe --profile-set normal   # back to Normal, HDR on
```

A running Display tools switches; otherwise it is started in the tray with that profile. The command returns once the
profile is applied, within about 20 seconds, with one of these exit codes:

| Exit code | Meaning |
|---|---|
| 0 | Applied |
| 1 | The choice couldn't be saved |
| 2 | Wrong arguments |
| 3 | Display tools didn't answer, or didn't start in time |

A shell doesn't wait for a windowed app. To read the exit code in PowerShell:
`(Start-Process DisplayTools.exe -ArgumentList '--profile-set','media' -Wait -PassThru).ExitCode`.

`DisplayTools.exe --background` starts in the tray without opening the panel (used by *Start with Windows*).

## Development

```
dotnet build src/DisplayTools.sln
dotnet test src/DisplayTools.sln -c Release          # everything, UI tests included
dotnet test tests/DisplayTools.Tests -c Release      # the gamma pipeline, settings, view models, the setup script
dotnet test tests/DisplayTools.UiTests -c Release    # end to end: drives the app's window
dotnet run --project src/DisplayTools
dotnet run --project src/DisplayTools.Cli -- check-lut 2.2 200 --brightness 50 --json -    # check a correction
```

It needs the .NET 10 SDK, and Inno Setup 6 for the setup (`winget install JRSoftware.InnoSetup`).

| Path | Contents |
|---|---|
| `src/DisplayTools` | WPF app (Fluent theme, tray icon, the panel, Start with Windows, updates) |
| `src/DisplayTools.Core` | Everything without UI: the correction (`LutGenerator`), applying and guarding it (`GammaApplyService`), HDR switching, the displays, settings |
| `src/DisplayTools.Interop` | The Windows display APIs |
| `src/DisplayTools.Cli` | Computes and checks corrections on the command line |
| `src/DisplayTools.DebugMonitors` | Prints the displays as Display tools sees them, as JSON |
| `tests/DisplayTools.Tests` | Core, the view models against fakes, the real window, and the setup script against the app |
| `tests/DisplayTools.UiTests` | End to end: starts `DisplayTools.exe` with simulated displays and uses it through UI Automation |
| `scripts/New-AppIcon.ps1` | Redraws the icons |
| `installer/DisplayTools.iss` | The Inno Setup script for the setup |
| `package.ps1`, `publish.ps1` | Build the setup, publish a GitHub release: see [Releases](#releases) |

### Testing

- **Profiles.** `DISPLAYTOOLS_PROFILE=name` runs a separate copy: its own settings and log
  (`%LOCALAPPDATA%\DisplayTools-name`), single-instance signals and Start with Windows entry. It neither touches nor
  talks to the installed copy. The UI tests run as such profiles.
- **Simulated displays.** With `DISPLAYTOOLS_SIMULATOR` set to a JSON file that lists displays, the app uses those
  instead of the real ones, and writes what it would send to the GPU to `<file>.ramps.json` (see `Simulator`).
- The UI tests and the window tests need a desktop session, and the desktop to themselves while they run.

### Releases

There is no CI: a release is built and published from a local checkout.

1. Set `<Version>` in `src/DisplayTools/DisplayTools.csproj` to `X.Y.Z`: it is the only version.
2. Write the notes at `docs/release-notes/vX.Y.Z.md`, for someone deciding whether to update now. Say plainly when what
   the displays show changes.
3. Run all the tests, commit and push `main`.
4. Run `.\publish.ps1`. It builds the setup (`package.ps1`, which also checks that the packaged app starts), creates
   the GitHub release with it, and confirms that GitHub's SHA-256 is that of the setup it built.

## Based on Gloam

Display tools started as a fork of [Gloam](https://github.com/halideworks/gloam) by halideworks, which
is both its base and its inspiration: the gamma correction, the way it is applied and guarded, and much of the code
come from there. Gloam also calibrates displays with a colorimeter and has a night mode and per-game settings; Display
tools keeps to gamma, brightness and profiles in one small panel.

Gloam itself started from Dylan Raga's
[win11hdr-srgb-to-gamma2.2-icm](https://github.com/dylanraga/win11hdr-srgb-to-gamma2.2-icm), which found out why SDR
looks washed out in Windows HDR mode. The panel follows [G-Helper](https://github.com/seerge/g-helper) by seerge.

[MIT license](LICENSE.txt), as Gloam. [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt) lists the components the setup
ships.
