# WinOpus — User Guide

A dual-pane file manager for Windows, modelled on the classic Amiga Directory Opus 4 way of working.

---

## Starting

- **Self-contained build**: run `WinOpus.exe`, nothing to install.
- **Framework-dependent build**: needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download).

Settings files are created next to the executable:

| File | Holds |
|------|-------|
| `buttons.json` | Button bank |
| `theme.json` | Colours |
| `drives.json` | Drive-column mappings and drive colours |
| `layout.json` | Bank size and the Options (replace policy, delete behaviour) |

---

## Directory windows

Two windows side by side. The **active** window is the **SOURCE**; the other is the **DEST**ination.
Copy, Move and similar commands always work from source to destination.

- Click anywhere in a window to make it active. **Right-click** activates a window without changing its selection.
- **Space** makes the other window active.
- Tabbing into a window, or clicking its directory field, also makes it active.

The title bar shows the volume name and free space, and the selection statistics:
`D 1/5  F 3/40  1.2 MB/80 MB` = 1 of 5 directories, 3 of 40 files, bytes selected / total.

### Selecting (DOpus style)

| Action | Effect |
|--------|--------|
| Click an entry | Toggles it (no Ctrl/Shift needed) |
| Click and drag | Selects, or deselects if you started on a selected entry, everything you pass over; drag above/below the window to scroll |
| `Insert` | Toggle the entry under the cursor and move down |
| `Ctrl+A` / `Ctrl+I` | Select all / toggle all |
| **Select** button | Select by AmigaDOS pattern: `#?.txt`, `#?.(lha|lzx)`, `~#?.info`, `file[0-9]` (also `*` and `?`) |

Commands deselect entries as they finish with them. If an entry fails or is skipped, it stays selected, so you can see what wasn't done.

### Moving around

| Action | How |
|--------|-----|
| Enter a directory | Double-click it, or Enter |
| Parent | Click the window's **outer border** (far left of the left window, far right of the right window), `↑`, Backspace, or **Parent** |
| Root | **Right-click** the outer border, `⌂`, or right-click **Parent** |
| All drives | `◎`, **Drives**, or Parent from a drive root |
| Type a path | Click the directory field, type, Enter (Esc puts it back) |

Folders are read in the background. If a folder can't be read (access denied), you stay where you were.

### Opening files

Double-click (or Enter) a text file (`.txt`, `.nfo`, `.guide`, `.log`, `.json`, no extension, …) to read it in the internal viewer. Other files open with their Windows program. A file with no associated program opens in the viewer.

---

## Drive column

The column on the left of the button bank lists drives and your own mappings.

| Action | Effect |
|--------|--------|
| Left-click | Read that drive / folder into the source window |
| Right-click | Next page of drives |
| Double-click | Choose the button's colour (remembered per drive letter) |

**Project → Edit Drives…** adds mappings such as `Docs → D:\Documents` or network paths.

---

## Button bank

| Mouse | Action |
|-------|--------|
| Left-click | Primary function |
| Right-click | Secondary function. Buttons that have one show a dog-ear in the corner |

Hover for a tooltip showing both functions.

### Default buttons

| Button | LMB | RMB |
|--------|-----|-----|
| All | Select all | Toggle |
| None / Toggle | Deselect all / toggle all | — |
| Select | Select by pattern | — |
| Copy / Move | Copy / move to destination | Copy As / Move As |
| Delete | Delete (Recycle Bin by default) | — |
| Rename | Rename, with `*` patterns | — |
| MakeDir | Create a directory | — |
| Clone | Copy entries within the source directory under new names | — |
| Parent | Parent | Root |
| Drives / Rescan | Drive list / re-read both windows | — |
| Read | Text viewer | Hex viewer |
| Run | Open selected entries with their programs | — |
| GetSizes | Count sizes of selected directories; shows `fits: Y/N` for the destination | — |
| Swap | Swap the two windows' directories | Show the source directory in both |
| Explorer, CMD, PowerShell | Open in the source directory | — |
| Notepad | Edit each selected file | — |
| Dir | Example of capturing a program's output in the viewer | — |

---

## File operations

### Copy and Move

- If a file already exists you are asked **Replace / Replace All / Skip / Skip All / Abort** (change this in **Project → Options**: ask, always replace, never replace, or replace only older files).
- Free space on the destination is checked first.
- Copying a directory into itself, or onto the same location, is refused with an explanation.
- Junctions and symbolic links inside a directory are **not followed**; you get a list of them at the end. A move leaves those directories in place.
- A move only removes the original after everything in it has been copied.
- **Abort** (or Esc) in the progress window stops between files.
- Datestamps are kept.

**Copy As / Move As** ask for a new name per entry (Okay / Skip / Cancel). **Clone** does the same inside the source directory.

### Delete

- Goes to the **Recycle Bin** by default. **Shift+Del** deletes permanently, after a confirmation.
- When deleting permanently, read-only files ask **Delete / Delete All / Skip / Abort**.
- Junctions inside a folder are removed as links. What they point to is never touched.

### Rename

The first requester has **From** and **As** fields.

- No `*`: you're asked for a new name for each entry in turn.
- `*` in **As** only: adds a prefix/suffix. From `dog`, As `HIRES*.pic` gives `HIRESdog.pic` (for every selected entry).
- `*` in both: changes a prefix/suffix. `HIRES*.pic` → `MEDRES*.iff`. Entries that don't match From are left alone.
- `*` in From but not As is refused, because it would give every file the same name.

Changing only the case of a name (`readme` → `README`) works.

### Drives list

On the `DRIVES:` list you can browse into drives. Copy, Move, Delete and Rename are refused there.

---

## Editing buttons

**Project → Edit Buttons…**

1. Pick a button on the left.
2. Set its label, colours (leave blank for the theme default), and tooltip.
3. For **Left click** and **Right click**:
   - **Type**: internal command or external program.
   - **Command / Program** and **Arguments** (use the token list).
   - **Flags** (as in DOpus 4's command editor):

| Flag | Meaning |
|------|---------|
| Do all files | Run once per selected entry: `{f}` / `{o}` take each entry in turn |
| Run async | Don't wait for the program to finish |
| Output window | Run in a console window that waits for a key at the end |
| Output to viewer | Capture the program's output and show it in the text viewer |
| CD destination | Working directory = destination (it's the source otherwise) |
| Rescan source / Rescan dest | Re-read a window when the command finishes |
| No filename quote | Don't put quotes round names from `{f}` `{F}` `{o}` `{O}` |
| Recursive dirs | Selected directories expand to every file inside them |

### Several steps

Each line of an internal function is a step:

```
ALL
COPY
```

If a step fails or a requester is cancelled, the rest don't run. `ABORT` stops on purpose, and `REQUEST Sure?` lets the user stop. Tick **Also split steps on ||** to write `COPY || RESCAN` on one line.

External programs normally finish before the next step starts. Tick **Run async** for programs like Notepad that stay open.

---

## Argument sequences (tokens)

| Token | Inserts |
|-------|---------|
| `{s}` / `{d}` | Source / destination directory |
| `{f}` / `{F}` | First / all selected entries, with path. They're deselected afterwards |
| `{fu}` / `{Fu}` | The same, but entries stay selected |
| `{o}` / `{O}` / `{ou}` / `{Ou}` | Names only |
| `{RsTitle: Default}` | Text requester |
| `{RdTitle: Default}` | Directory requester |
| `{RfTitle: Default}` / `{RFTitle: Default}` | File / multi-file requester |
| `{p}` | Parent of the source directory |
| `{n}` | Number of selected entries |
| `{ext}` / `{size}` | Extension / size of the first file |
| `{date}` `{time}` `{datetime}` | Now |
| `{env:VAR}` | Environment variable |

In a requester's Default, `[o]` `[f]` `[s]` `[d]` insert the first name, first path, source and destination. For example, `ren {f} {RsNew name:[o].bak}`.
Names are quoted unless **No filename quote** is set. A very long `{F}` list is split over several runs of the program.
The older `{Rs"Prompt"}` form still works. Braces that aren't tokens, such as PowerShell `{ $_ }`, are left alone.

---

## Internal commands

Optional arguments are in brackets. Names can be quoted.

| Command | Action |
|---------|--------|
| `COPY [name] [destdir]` | Copy selected (or the named entry) to the destination |
| `COPYAS [name] [newname]` | Copy under a new name |
| `MOVE [name] [destdir]` / `MOVEAS [name] [newname]` | Move |
| `CLONE [name] [newname]` | Copy within the source directory |
| `DELETE [name]` | Delete |
| `RENAME [name newname]` | Rename (see above) |
| `MAKEDIR [name]` | Create a directory (asks if no name) |
| `ALL`, `NONE`, `TOGGLE` | Select all / none / toggle (`SELECTALL`, `DESELECT`, `INVERT` also work) |
| `SELECT [pattern] [ONLYFILES/ONLYDIRS]` | Select by AmigaDOS pattern (asks if no pattern) |
| `PARENT`, `ROOT`, `DRIVES`, `SCANDIR path` | Navigate the source window |
| `RESCAN` | Re-read both windows and the drive list |
| `NEXTDRIVES` | Next page of the drive column |
| `READ`, `HEXREAD`, `SMARTREAD` | Viewer: text, hex, or whichever suits the file |
| `RUN` | Open selected entries with their programs |
| `SWAP` (`SWAPWINDOW`) | Swap the two windows' directories |
| `COPYWINDOW` | Show the source directory in the destination too |
| `OTHERWINDOW` | Make the other window active |
| `GETSIZES` | Count selected directories' sizes; `fits: Y/N` in the title bar |
| `REQUEST message` | Okay / Cancel; Cancel stops the function |
| `BEEP`, `CONFIGURE` | Beep / open configuration |
| `ABORT` / `STOP` | Stop the function |

Anything else is an **external program**: the first word (or a quoted path) is the program and the rest are its arguments.

---

## Options and colours

**Project → Options / layout…** sets the bank size (rows × columns), the replace policy, and the delete behaviour.

**Project → Colours…** edits every colour (windows, headers, selection, directory and file names, drive column, buttons, button bevel) and the button and lister fonts. Presets: Classic, Dark, Amiga / DOpus 4.

**Project → Classic DOpus 4 look…** switches to the Directory Opus 4 bank (7 × 6, colour-grouped columns: blue selection and navigation, purple file operations with a red DELETE, orange tools, black shells, red viewers) and the Amiga palette. Your `buttons.json` and `theme.json` are copied to `.bak` first. "Colours only" keeps your buttons.

Bank buttons are drawn the DOpus way: flat colour, a 1-pixel light/dark bevel, no gaps, and a folded corner on buttons with a right-mouse function. Row height is set in Options (16–18 px looks like DOpus 4).
For the real Amiga text, install a Topaz TrueType font and choose it as the button and lister font in Colours.

---

## Keyboard

| Key | Action |
|-----|--------|
| `Space` | Other window |
| `Enter` | Open the entry under the cursor |
| `Backspace` | Parent |
| `Insert` | Toggle entry, move down |
| `Ctrl+A` / `Ctrl+I` | Select all / toggle |
| `F2` | Rename |
| `F5` | Rescan |
| `Del` / `Shift+Del` | Delete (Recycle Bin) / delete permanently |

---

## Viewer

- Text: UTF-8 if the file is valid UTF-8, otherwise ISO-8859-1 (Amiga text). Shows the first 8 MB.
- Hex: offset, hex and ASCII. Shows the first 1 MB.
- `SMARTREAD` and double-click choose hex for binary files.
- Esc closes the viewer.
