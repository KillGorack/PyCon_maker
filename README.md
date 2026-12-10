# Icon Library

Browse icon libraries side by side, style them like the Lucide customizer (color, stroke width, size,
non-scaling stroke) and export SVG or PNG. Avalonia, .NET 9, runs on Linux and Windows.

## Library folder
```
library/
  KillGorack/      my own icons (in git)
  Lucide/          lucide-static icons/*.svg + tags.json + LICENSE (not in git)
  <any folder>/    drop in a folder of SVGs and press Scan (F5): it becomes a library
  .cache.db        scan index (SQLite), safe to delete
```
- Folder name = library, file name = icon name. Subfolders are included.
- Any SVG works. Transforms and the viewBox are baked in, and colors and stroke widths are dropped,
  so every icon takes the customizer's settings (default stroke width 2, like Lucide).
- A `tags.json` (`{"icon-name": ["tag", ...]}`) at the top of a library folder adds search tags.
- Files that can't be read are skipped; the toolbar note lists them on hover.

To add or update Lucide: download `lucide-static` from npm, then copy `package/icons/*.svg`,
`package/tags.json` and `package/LICENSE` into `library/Lucide/`.

## Run
```
dotnet run
```
The library folder is found next to or above the app, or chosen with the folder button (remembered).

## Install on Linux (this PC)
```
dotnet publish -c Release -r linux-x64 --self-contained false -p:PublishSingleFile=true -o ~/.local/share/IconLibrary/app
ln -sf ~/.local/share/IconLibrary/app/IconLibrary ~/.local/bin/icon-library
```
Menu entry: `~/.local/share/applications/icon-library.desktop` (Exec `~/.local/bin/icon-library`).
To update, rerun the publish line.

## Install on Windows
Build (on the Linux PC):
1. `cd /home/dave/dev/python/PyCon_Maker`
2. `dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish/win`
3. Expect one file, `publish/win/IconLibrary.exe` (about 80 MB, .NET included, nothing else to install).

On the Windows PC:
1. Make a library folder, e.g. `C:\Icons\library`.
2. Put each icon set in its own subfolder: `library\<LibraryName>\` (copy `KillGorack` and `Lucide` too if wanted).
3. Start `IconLibrary.exe` and pick `C:\Icons\library` when asked (remembered).
4. The toolbar shows the icon count and each subfolder appears in the sidebar.

Notes:
- The exe is unsigned, so SmartScreen may warn on first start (or IT policy may block it).
- Filled icons work and take the color; the stroke slider only affects stroked parts.
- Multi-color icons become one color (all colors are dropped).
- Skipped files: hover the toolbar note to see which and why.

## Use
- Click selects, Ctrl+click adds, Shift+click selects a range, Ctrl+A all, Esc clears.
- Export appears in the customizer when icons are selected. SVG keeps `currentColor` when Color is
  empty; PNG uses black.
