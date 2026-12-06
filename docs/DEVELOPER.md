# WinOpus — Developer Guide

## Overview

WPF (.NET 10) dual-pane file manager (project folder/namespace may still say Opus4Net; the product name is WinOpus).

**Goals of the architecture**

- Keep the classic dual-lister + programmable button bank model.
- Make buttons and themes data-driven (`buttons.json`, `theme.json`).
- Prefer small, focused classes over a large framework.
- Stay on WPF for rapid UI work and good Windows integration.

---

## Project layout

```
Opus4Net/
├── App.xaml / App.xaml.cs          Application entry + shared styles
├── MainWindow.xaml(.cs)           Shell: dual listers + button bank + clock
├── DopusLister.xaml(.cs)          One directory pane (drive strip, list, path bar)
├── CommandEngine.cs               Parses and runs button / keyboard commands
├── Models.cs                      FileSystemEntry, DopusButton, UiTheme, …
├── ButtonEditorWindow.*           Rich button configuration UI
├── ThemeDialog.*                  Colour / theme editor
├── ProgressWindow.*               Simple progress UI for copy/move/delete
├── InputDialog.*                  Replacement for VB InputBox
├── publish.bat                    Framework-dependent + self-contained publish
├── docs/
│   ├── USER.md                    End-user documentation
│   └── DEVELOPER.md               This file
└── README.md                      Short overview
```

---

## Core types

### `FileSystemEntry`
Represents one row in a lister (file or directory).  
Implements `INotifyPropertyChanged` for selection binding.

### `DopusButton`
Persisted button definition:

| Field | Role |
|-------|------|
| `Label`, `BackgroundHex`, `ForegroundHex`, `Tooltip` | Appearance |
| `LeftCommand` / `RightCommand` | Full command string(s) the engine runs |
| `LeftArgs` / `RightArgs` | Structured args (editor round-trip) |
| `LeftIsExternal` / `RightIsExternal` | Hint for the editor |
| `LeftIsSequence` / `RightIsSequence` | Multi-step execution |

At runtime the main window combines structured fields into a single string via `BuildCommand()` and passes it to `CommandEngine.ExecuteAsync`.

### `UiTheme`
All major UI colours. Loaded/saved as `theme.json`. Applied by `MainWindow.ApplyTheme()` and `DopusLister.ApplyTheme()` / `ApplyRoleColors()`.

### `CommandEngine`
- Expands prompt tokens (`{Rs…}`, `{Rp…}`, `{Rf…}`) first (cancel aborts).
- Expands path/file/env tokens.
- Supports multi-line sequences and `||` separators.
- Dispatches internal verbs; everything else is treated as an external process.
- Shows `ProgressWindow` for long filesystem operations.

---

## Command execution flow

```
Button click / key
    → MainWindow.BuildCommand(button, left|right)
    → CommandEngine.ExecuteAsync(raw)
         → split into steps (newlines / ||)
         → for each step:
              ExpandPromptTokens  (may return null → abort)
              Expand path + file + env tokens
              switch (verb) → internal handler
                            → else LaunchExternal
```

### Adding a new internal command

1. Add a `case "MYCMD":` in `CommandEngine.ExecuteSingleAsync`.
2. Optionally document it in `docs/USER.md`.
3. Optionally add a default button that uses it.

### Adding a new token

1. Expand it in `CommandEngine` (path block or `ExpandFileTokens`).
2. Add a `ListBoxItem` in `ButtonEditorWindow.xaml` so users can insert it.
3. Document it in `docs/USER.md`.

---

## UI structure

### MainWindow
- Top bar (title + clock/memory)
- Two `DopusLister` controls + splitter
- Button bank (`UniformGrid` 4×7) built in code from `_buttons`
- Owns theme + button config load/save

### DopusLister
- Header (role badge + stats)
- Vertical drive strip (`StackPanel` of buttons)
- `ListView` + `GridView` for entries
- Path bar (Parent / path text / Root / Drives)
- Raises `Activated` and `FileDoubleClicked`
- Selection: prefers `ListView.SelectedItems`; keeps `FileSystemEntry.IsSelected` in sync

### Styles
Defined in `App.xaml`:

- `OpusButton` — classic raised bevel look
- `DriveButton` — narrow drive-strip variant
- `PathBox` — path/argument text boxes
- `OpusHeader` — list column headers

---

## Persistence

| File | Format | Written by |
|------|--------|------------|
| `buttons.json` | `List<DopusButton>` | MainWindow / ButtonEditor |
| `theme.json` | `UiTheme` | MainWindow / ThemeDialog |

Both use `System.Text.Json` with indented output. Paths are relative to `AppContext.BaseDirectory`.

---

## Build & publish

```bat
dotnet build -c Release
```

`publish.bat` produces:

1. **Framework-dependent** (`dist\framework-dependent\`) — small, needs .NET 10 Desktop Runtime  
2. **Self-contained single-file** (`dist\self-contained-single-exe\`) — larger, no runtime required

Target framework: `net10.0-windows` with `UseWPF`.

---

## Design notes & future work

**Current intentional limits**

- No Native AOT (WPF support is limited).
- No drag-and-drop between panes yet.
- Column header click sorting is prepared in the lister but not fully wired.
- No bookmarks / hotlist / filters.
- Sequences are linear only (no conditions beyond `ABORT`).

**Good next steps**

1. Wire `GridViewColumnHeader` click → sort `Entries` (or a `CollectionView`).
2. Simple filter box per lister (name pattern).
3. Drag-drop Source → Destination using the existing COPY/MOVE logic.
4. Optional icon column (shell icons via `System.Drawing` / P/Invoke, or a small cache).
5. If binary size becomes critical: evaluate Avalonia + Native AOT, keeping the same models and command engine.

**Portability mindset**

Keep filesystem and command logic in plain C# (`CommandEngine`, models).  
UI (WPF) stays thin so a later port only rewrites the presentation layer.

---

## Coding conventions

- Nullable reference types enabled.
- Implicit usings enabled.
- Prefer `async` for filesystem-heavy work that shows progress.
- Do not add a Microsoft.VisualBasic dependency; use `InputDialog` instead.
- When changing default buttons, update both `MainWindow.CreateDefaultButtons` and the reset path in `ButtonEditorWindow`.
