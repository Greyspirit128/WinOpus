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

- Dual listers with Source / Destination roles
- **Drive column** in the button bank: LMB goes to drive, RMB pages through drives/mappings
- Button bank with left-click primary and right-click secondary functions
- Rich button editor: internal/external, arguments, sequences, token picker
- Tokens: `{s}` `{d}` `{f}` `{F}` `{Rs"…"}` `{env:VAR}` and more
- Multi-step sequences (newlines or `||`)
- Colours & Theme dialog with presets (`theme.json`)
- Progress UI for copy / move / delete
- Internal text + hex viewer
- Keyboard: F5, F2, Del, Ctrl+A, Ctrl+I, Backspace, Enter

Requires Windows. Framework-dependent build needs .NET 10 Desktop Runtime; self-contained does not.
