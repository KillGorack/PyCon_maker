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

## Windows build
```
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish/win
```
Copy `publish/win/IconLibrary.exe` to the Windows PC and pick the library folder on first start.

## Use
- Click selects, Ctrl+click adds, Shift+click selects a range, Ctrl+A all, Esc clears.
- Export appears in the customizer when icons are selected. SVG keeps `currentColor` when Color is
  empty; PNG uses black.
