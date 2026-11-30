# MinimizeToTray Clean

A small, portable Windows tray utility written in C# and WinForms. Hide application windows, restore them from the tray, and customize global shortcuts.

This is an independent reimplementation of [sandwichdoge/MinimizeToTray](https://github.com/sandwichdoge/MinimizeToTray), based on the functionality at commit [`917b56a`](https://github.com/sandwichdoge/MinimizeToTray/tree/917b56a750626998d3a05f029ec09c01ee61679e). It is not an official upstream release. Upstream translations and the original MIT copyright notice are preserved.

## Features

- Hide the active window with **Alt+F1**.
- Restore the last hidden window with **Alt+F2**, or all windows with **F10**.
- Restore individual windows from the tray menu.
- Configure shortcuts, focus behavior, restoration on exit, and optional user-level autostart.
- Recover the hidden-window list after the tray application crashes or restarts.
- Control windows by process name or title from the command line.
- Six upstream UI languages: English, Russian, German, French, Japanese, and Chinese. New explanatory messages are available in English and Russian.
- Optional force-quit on Alt+F4, disabled by default and enabled only after a warning about unsaved work.

The implementation uses standard .NET Framework libraries and documented Windows window-management APIs. It contains no AutoIt runtime, embedded native-code payloads, executable-memory allocation, keyboard hooks, telemetry, network requests, or downloaded dependencies. The application does not request elevation automatically.

## Run

Requires Windows 10/11 and .NET Framework 4.8.

Build the executable or use a published build, then run `MinimizeToTray.Clean.exe`. Right-click the tray icon for settings and the hidden-window list. Double-click the icon or launch the executable again to open settings.

Avoid running the original MinimizeToTray simultaneously because the default shortcuts overlap. Managing elevated application windows requires matching privileges. Some games and specialized windows may not respond like ordinary desktop applications.

Settings and the recovery journal are stored in `%LOCALAPPDATA%\MinimizeToTrayClean`. Autostart is opt-in and uses the current user's Windows Run registry key. To uninstall, disable autostart, exit through the tray, and delete the application folder.

## Command line

```text
MinimizeToTray.Clean.exe -p firefox.exe -H
MinimizeToTray.Clean.exe -p firefox.exe -S
MinimizeToTray.Clean.exe -t "part of a window title" -H
MinimizeToTray.Clean.exe -t "part of a window title" -S
MinimizeToTray.Clean.exe --restore-all
MinimizeToTray.Clean.exe --exit
MinimizeToTray.Clean.exe --help
```

`-H` hides; `-S` shows. Flags are case-sensitive; process names and title matching are not. Commands use the running tray instance or start one, so hidden windows remain accessible. This intentionally differs from the original standalone CLI behavior.

Exit codes: `0` success, `1` failure, `2` invalid command, `3` no matching operation completed. Because the executable is a GUI application, PowerShell scripts should use `Start-Process -Wait -PassThru` when they need its exit code.

## Build and test

No package manager or network access is required. The build script uses the compiler included with .NET Framework.

```powershell
powershell -NoProfile -File .\build.ps1
powershell -NoProfile -File .\test.ps1
```

Tests require an interactive Windows desktop where global hotkeys can be registered. They create their own windows and a separate target process; they do not enable autostart or terminate unrelated applications.

The initial build passed **45 checks**, including cross-process hide/restore, tray IPC, recovery after tray restart, settings persistence, hotkey collision handling, and maximized-window restoration. The generated executable and release ZIP passed a local Microsoft Defender scan on 2026-11-30. This is a point-in-time local result, not a guarantee about future detections or a VirusTotal report. The executable is unsigned; SmartScreen may warn about an unknown publisher.

See [VALIDATION.txt](VALIDATION.txt) for test scope and limitations, and [README.txt](README.txt) for detailed Russian instructions.

## По-русски

Запустите `MinimizeToTray.Clean.exe`. **Alt+F1** скрывает окно, **Alt+F2** возвращает последнее, **F10** возвращает все. Настройки находятся в меню значка в трее. После сбоя запустите программу повторно: сохранённые окна будут доступны в этом меню.

## License and attribution

Released under the [MIT License](LICENSE). The original copyright notice, `Copyright (c) 2018 sandwichdoge`, is retained. Upstream translations originate from the linked repository snapshot. The C# implementation was created with assistance from OpenAI Codex.

The name “Clean” describes the implementation choices, and is not a claim that the upstream project is malicious or that antivirus warnings can never occur.
