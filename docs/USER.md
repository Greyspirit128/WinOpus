# WinOpus — User Guide

A dual-pane file manager for Windows, inspired by classic Amiga dual-pane directory tools.

---

## Menus

Configuration is reached from the menu bar (classic style), not from buttons above the bank:

| Menu | Items |
|------|--------|
| **Project** | Configure…, Edit Buttons…, Edit Drives…, Colours…, Reload, About, Exit |
| **Function** | Rescan, Swap panes, Select All / None / Invert |

**Project → Configure…** opens a small hub (like ConfigOpus) with Buttons / Drives / Colours / Reload.

Double-click a function button still opens the button editor for that slot. Double-click a drive button picks its colour.

## Starting the program

- **Self-contained build**: double-click `WinOpus.exe` — no install required.
- **Framework-dependent build**: requires the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download).

On first run the program creates:

| File | Purpose |
|------|---------|
| `buttons.json` | Button bank configuration |
| `theme.json` | Colour / theme settings |

Both sit next to the executable.

---

## The dual panes (Listers)

Two side-by-side directory views.

- Click the **header bar** (or anywhere in a pane) to make it the **Source**.
- The other pane becomes the **Destination**.
- Source header is blue (by default); Destination is orange.
- Operations such as Copy / Move always go **Source → Destination**.

### Navigation

| Action | How |
|--------|-----|
| Open folder | Double-click it (or select + Enter) |
| Parent directory | `↑` button, left thin border, Backspace, or Parent button |
| Root of drive | `⌂` button or Root button |
| All drives | `◎` button, Drives button, or navigate up from a drive root |
| Jump to drive | Click a letter in the vertical **drive strip** on the left of each pane |
| Type a path | Edit the path box at the bottom of a pane and press Enter |

### Selection

- Click items to select (Ctrl/Shift for multi-select as usual).
- **All** / **None** / **Invert** buttons, or:
  - `Ctrl+A` — select all
  - `Ctrl+I` — invert selection
- Selected items are what Copy, Move, Delete, Rename, and external programs act on.

---


## Drive column (left side of button bank)

Classic Opus style: the **leftmost column** of the button bank is reserved for drives and mappings.

| Action | Effect |
|--------|--------|
| **Left-click** a drive button | Navigate the **Source** pane to that path |
| **Right-click** any drive button (or empty slot) | Cycle to the **next page** of drives |
| Page indicator | Bottom of the column shows `1/2`, `2/2`, etc. |

### Automatic drives

Ready volumes from Windows (`C:`, `D:`, …) appear automatically with free-space tooltips.

### Manual mappings

Click **Edit Drives…** to add folder shortcuts (e.g. `Docs` → `D:\Documents`, network paths). Manual entries are stored in `drives.json` and appear after automatic drives. Right-click paging walks through the combined list.

### Function buttons

The remaining grid is **4×6** programmable function buttons (narrower than a full-width bank so the drive column fits). Same LMB/RMB/double-click behaviour as before.

## The Button Bank

Bottom of the window: a 4×7 grid of programmable buttons.

| Mouse | Action |
|-------|--------|
| **Left-click** | Run the **primary** function |
| **Right-click** | Run the **secondary** function (classic Opus style) |
| **Double-click** | Open the Button Editor focused on that button |

Hover for a tooltip that shows both functions.

### Built-in buttons (defaults)

| Button | LMB | RMB |
|--------|-----|-----|
| All / None / Invert | Selection helpers | — |
| Copy / Move | Copy or Move selected → destination | Opposite of LMB |
| Delete | Delete selected (with confirm) | — |
| Rename | Rename selected | — |
| MakeDir | Create folder (prompts for name) | — |
| Parent / Root / Drives | Navigate | Alternate nav |
| Rescan | Refresh both panes + drive strips | — |
| Swap | Swap source ↔ destination (roles + paths) | — |
| Read / Hex | Internal text or hex viewer | Opposite mode |
| CMD / PowerShell | Shell opened in source path | — |
| Notepad / Edit | Open first selected file | — |
| Explorer | Open source path in Explorer | — |

---

## Editing buttons

Click **Edit Buttons…** or double-click any bank button.

1. Select a button in the left list.
2. Set **Label**, background/foreground colours, optional tooltip.
3. Configure **Left Click** and **Right Click** independently:
   - **Type**: Internal command or External program
   - **Command / Program**: verb or path to `.exe` (Browse… available)
   - **Arguments**: command-line arguments and tokens
   - **Sequence**: when ticked, each line in Arguments is a separate step run in order
4. Use the token list (double-click or Insert) to drop tokens into Arguments.
5. **Save All** writes `buttons.json`.

### Sequences

Tick **Sequence**, then put one command per line:

```
COPY
RESCAN
```

Or on one line with `||`:

```
COPY || RESCAN
```

`ABORT` or `STOP` ends a sequence early (e.g. after a cancelled prompt).

---

## Tokens (template variables)

Tokens are expanded just before a command runs.

| Token | Meaning |
|-------|---------|
| `{s}` | Source path |
| `{d}` | Destination path |
| `{p}` | Parent of source path |
| `{f}` | First selected item, full path, quoted |
| `{F}` | All selected items, full paths, quoted |
| `{fu}` | First selected full path, **unquoted** |
| `{o}` | First selected name only, quoted |
| `{O}` | All selected names, quoted |
| `{ou}` | First selected name, unquoted |
| `{n}` | Number of selected items |
| `{ext}` | Extension of first selected file (e.g. `.txt`) |
| `{size}` | Size in bytes of first selected file |
| `{date}` | Current date `yyyy-MM-dd` |
| `{time}` | Current time `HH:mm:ss` |
| `{datetime}` | Current date + time |
| `{Rs"prompt"}` | Ask the user for a string |
| `{Rp"prompt"}` | Ask the user for a path |
| `{Rf"prompt"}` | Ask the user for a filename |
| `{env:VAR}` | Value of environment variable `VAR` |

**Examples**

```
notepad.exe {f}
cmd.exe /k cd /d "{s}"
MAKEDIR {Rs"New folder name"}
explorer.exe "{s}"
```

---

## Internal commands

| Command | Action |
|---------|--------|
| `COPY` | Copy selected → destination |
| `MOVE` | Move selected → destination |
| `DELETE` | Delete selected (confirmation) |
| `RENAME` | Rename each selected item (prompt) |
| `MAKEDIR` | Create directory in source (name from args/prompt) |
| `SELECTALL` / `ALL` | Select everything in source |
| `NONE` / `DESELECT` | Clear selection |
| `INVERT` | Invert selection |
| `PARENT` | Go up one level |
| `ROOT` | Go to drive root |
| `DRIVES` | Show drive list |
| `RESCAN` / `REFRESH` | Reload both panes and drive strips |
| `READ` | Open first selected file in text viewer |
| `HEXREAD` | Open first selected file in hex viewer |
| `SWAP` | Swap source/destination roles and paths |
| `ABORT` / `STOP` | Stop a multi-step sequence |

Anything else is treated as an **external program** (the first token is the executable, the rest are arguments).

---

## Colours & theme

Click **Colours…** on the button bank bar.

- Edit colours for window, listers, source/dest headers, button bank, selection, directory names, etc.
- Presets: **Classic Opus**, **Dark**, **Amiga Workbench**.
- Changes are saved to `theme.json` and applied immediately.
- Individual buttons can still override background/foreground in the Button Editor.

---

## Keyboard shortcuts

| Key | Action |
|-----|--------|
| `F5` | Rescan both panes |
| `F2` | Rename selected |
| `Delete` | Delete selected |
| `Ctrl+A` | Select all (in focused pane) |
| `Ctrl+I` | Invert selection |
| `Backspace` | Parent directory |
| `Enter` | Open selected folder / file |

---

## Viewer

Double-click a file (or use Read / Hex buttons) to open the internal viewer.

- Text mode tries UTF-8, falls back to system default.
- Hex mode shows offset + hex + ASCII (capped at 128 KB for safety).

---

## Tips

- Right-click is intentional: many default buttons pair related actions (Copy/Move, Read/Hex, Parent/Root).
- Sequences are useful for “do this, then refresh” workflows.
- Drive strip letters highlight the volume of the current path.
- If a button does nothing, check the tooltip and the Button Editor — the command may be empty or the path may need quoting.
