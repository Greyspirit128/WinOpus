# WinOpus

A dual-pane file manager for Windows, inspired by classic Amiga dual-pane directory tools (non-Magellan era).

**This project is not affiliated with, endorsed by, or related to GPSoftware or Directory Opus.**

## Documentation

| Doc | Audience |
|-----|----------|
| [docs/USER.md](docs/USER.md) | End users |
| [docs/DEVELOPER.md](docs/DEVELOPER.md) | Developers |

## Quick start

```bat
dotnet build -c Release
dotnet run
```

Or run `publish.bat` for framework-dependent and self-contained builds.

## Feature summary

- Dual directory windows with Source / Destination roles, DOpus click-to-toggle and drag selection, selected/total statistics
- Hidden Parent/Root button on each window's outer border, Space to switch windows
- Drive column in the button bank: LMB reads the drive, RMB pages through drives and mappings
- Programmable button bank with left- and right-click functions, multi-step functions and DOpus 4 function flags
  (Do all files, Run async, Output window/viewer, CD destination, Rescan, No filename quote, Recursive dirs)
- DOpus argument sequences: `{s}` `{d}` `{f}` `{F}` `{o}` `{O}` `{fu}` … and requesters `{RsTitle: Default}` `{Rd}` `{Rf}` `{RF}`
- Safe copy / move / delete: replace policy with Replace/Skip/All/Abort, free-space check, no copying into itself,
  junctions not followed, Recycle Bin by default, nothing allowed on whole drives
- Rename with DOpus `*` patterns, Copy As / Move As / Clone, Select by AmigaDOS pattern, GetSizes
- Text / hex viewer, Colours dialog with presets, Options dialog

Requires Windows. Framework-dependent build needs .NET 10 Desktop Runtime; self-contained does not.
