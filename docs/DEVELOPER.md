# WinOpus — Developer Guide

WPF (.NET 10, `net10.0-windows`) dual-pane file manager. The project folder and namespace are `Opus4Net`; the product and assembly name is WinOpus.
Behaviour follows the Directory Opus 4 manual (`docs/DirOpus4Manual.pdf`) where it makes sense on Windows.

---

## Layout

```
Opus4Net/
├── Core/                      UI-free logic (no WPF references), unit-testable
│   ├── FileOps.cs             Copy / move / delete engine with safety checks
│   ├── PathSafety.cs          Drive-root, same/sub-path, valid-name checks
│   ├── TokenExpander.cs       {s} {f} {Rs…} … argument sequences
│   ├── WildcardRename.cs      DOpus * rename rules
│   └── AmigaPattern.cs        AmigaDOS wildcard → Regex (Select)
├── CommandEngine.cs           Runs button functions: internal verbs + external programs
├── MainWindow.xaml(.cs)       Shell: listers, drive column, button bank, config load/save
├── DopusLister.xaml(.cs)      One directory window
├── Dialogs.cs                 ChoiceDialog, DispatcherFileOpUi, Requesters, TextViewer
├── Models.cs                  FileSystemEntry, DopusButton, FunctionFlags, UiTheme,
│                              LayoutSettings, DefaultButtons
├── ButtonEditorWindow.*       Button editor (functions, flags, tokens)
├── LayoutDialog.*             Options: bank size, replace policy, delete behaviour
├── ThemeDialog.*, ColorPickerDialog.*, DriveEditorWindow.*, RenameDialog.*,
│   InputDialog.*, ProgressWindow.*, ConfigureHubWindow.*
└── docs/
```

---

## Command flow

```
Button click / key
  → MainWindow.BuildFunction(button, right)  → (commands, flags, splitPipes)
  → CommandEngine.ExecuteAsync
       steps = lines (and "||" when splitPipes)
       for each step:
         internal verb? → TokenExpander.Expand(args) → RunInternalAsync
         else           → TokenExpander.Prepare (requesters asked once)
                          → per entry (Do all files) or batched {F} → LaunchAsync
       a step returning false (error, cancel, ABORT) stops the function
       then Rescan source / dest flags
```

`BuildFunction` rules:
- External: `"program" args`, with argument lines joined by spaces.
- Internal: `COMMAND args`. If the args have several lines, the command (if any) is the first step and each line is a further step.

### File operations

`CommandEngine.TransferAsync` / `DeleteAsync`:
1. Refuse anything on the `DRIVES:` list (`RefuseDrives`).
2. Collect new names (Copy As / Move As / Clone).
3. `FileOps.ValidateTransfer` per item: drive roots, invalid names, same location, directory into itself.
4. `RunJobAsync` shows `ProgressWindow`, disables the main window (`SetBusy`), and runs `FileOps` on a worker thread.
   Questions (overwrite, errors, protected files, free space) go through `DispatcherFileOpUi`, which marshals to the UI thread.
5. Completed entries are deselected; failed ones stay selected. Windows are refreshed, keeping the selection.

`FileOps` guarantees:
- It never recurses into reparse points (junctions or symlinked directories). When deleting, it removes the link itself.
- A move deletes the source only when every file arrived (no skips, errors, or skipped links).
- On the same volume, a move is a rename (`Directory.Move` / `File.Move`). A clash with an existing directory falls back to copy-merge-delete.
- Cancellation (Abort) is checked between files.
- The Recycle Bin uses `Microsoft.VisualBasic.FileIO.FileSystem`, which is part of the base .NET runtime (no extra package).

### Tokens

`TokenExpander` works in a single regex pass, so inserted text (file names, requester answers) is never expanded again.
`Prepare()` asks the requesters once and keeps the answers in placeholder slots. `PreparedCommand.Expand()` can then run per entry.
`TokenContext.Consumed` collects the entries used by `{f}` `{F}` `{o}` `{O}`, so the engine can deselect them.

---

## Directory window (`DopusLister`)

- Selection is `FileSystemEntry.IsSelected`, bound to `ListViewItem.IsSelected`. `ListView.SelectedItems` is not used.
- Mouse handling replaces the ListView's own: click toggles, drag paints the new state, double-click undoes the first toggle and opens the entry.
  Clicks outside items (header, scrollbar) fall through to normal behaviour.
- `LoadDirectoryAsync` reads on a worker thread and only commits on success. A generation counter drops stale results.
  `RefreshAsync()` reselects entries by name.
- Activated by mouse (either button) or keyboard focus, so keyboard commands act on the window the user is in.
- Theme colours are `DynamicResource`s (`SelBg`, `SelFg`, `DirFg`, `FileFg`), replaced in `ApplyTheme`.
  `ListViewItem` has a plain template so Windows' own selection colours don't override them.

---

## Adding things

**Internal command**: add the verb to `CommandEngine.InternalVerbs`, add a `case` in `RunInternalAsync`, and document it in `docs/USER.md`.

**Token**: add a case in `TokenExpander.Resolve` (or `TryParseRequester` for requesters), a `ListBoxItem` in `ButtonEditorWindow.xaml`, and a line in `docs/USER.md`.

**Function flag**: add a value to `FunctionFlags`, an entry in `ButtonEditorWindow.FlagInfo`, and handle it in `CommandEngine`.

**Default button**: edit `DefaultButtons.Create()` in `Models.cs`. It is the only definition; the editor's Reset uses it too.

---

## Persistence

| File | Type | Notes |
|------|------|-------|
| `buttons.json` | `List<DopusButton>` | Flags are stored as numbers. A blank colour means the theme default |
| `theme.json` | `UiTheme` | A file without `ThemeVersion` gets a one-time migration |
| `drives.json` | `List<DriveButton>` | `IsAutomatic=false`: manual mapping. `IsAutomatic=true`: colour override for that drive letter |
| `layout.json` | `LayoutSettings` | Bank size, `ReplacePolicy`, `DeleteToRecycleBin`, `ConfirmDelete` |

All files use `System.Text.Json`, indented, in `AppContext.BaseDirectory`.

---

## Build & publish

```bat
dotnet build -c Release
publish.bat
```

`publish.bat` writes `dist\framework-dependent\` (needs the .NET 10 Desktop Runtime) and `dist\self-contained-single-exe\`. It only clears those two folders.

---

## Not done yet

- Column-header sorting, name filter, drag-and-drop / Click-M-Click between windows
- Buffers (DOpus' directory history), DirTree, Search, Comment/Protect/DateStamp equivalents
- Filetype actions beyond "text → viewer, everything else → Windows association"

## Conventions

- Nullable reference types and implicit usings are on. WPF projects need `using System.IO;` explicitly.
- Keep file-system logic in `Core/` (no WPF types) so it stays testable and portable.
- File-system work that can take time runs on a worker thread and reports progress.
