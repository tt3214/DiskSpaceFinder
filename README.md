# Disk Space Finder

Shows which folders and files are using the most space on a drive. Part of Windows Utility Hub.
One small `.exe`, no installer, no administrator rights. **Read-only:** it never deletes, moves or changes anything.

## Features
- Pick a drive (the Windows drive is chosen for you) or any folder, then select **Scan**.
- Shows the biggest folders and files first, with the size, the share of the folder and a simple bar.
- Double-click a folder to look inside it. **Up** (or Backspace) goes back. **Biggest files** lists the largest files anywhere in the scan.
- **Open in Explorer** shows the selected folder or file in File Explorer, so you can decide what to do yourself.
- Drive size, used and free space shown at the top.
- Scans in the background with live progress (items found, folder being read) and a **Cancel** button.
- Folders it cannot read (access denied) are skipped and counted: "12 folders could not be read".
- Junctions and symbolic links are not followed, so nothing is counted twice and loops cannot happen.
- Shortcut: `DiskSpaceFinder.exe --scan="D:\Photos"` starts scanning straight away.

## Good to know
- Sizes are file sizes, not the space used on disk (File Explorer's "Size on disk" can be a little higher).
- Without administrator rights some system folders cannot be read. The total can then be lower than the "used" figure Windows shows for the drive.
- Files that OneDrive keeps online only are counted at their full size.
- To keep memory small on a full drive, each folder keeps its 50 biggest files by name. The rest are added together as "Smaller files in this folder".

## Privacy
Everything happens on this PC. No network access, nothing is saved or uploaded.

## Build and test
```powershell
cd source; dotnet build -c Release       # bin\Release\net48\DiskSpaceFinder.exe
cd ..\tests; dotnet run -c Release       # unit tests (temporary folders only, removed afterwards)
```
Set the environment variable `WUH_SAMPLE=1` to show made-up sample results (used for website screenshots).

## Screenshots
Made-up sample results (`WUH_SAMPLE=1`), so no real folder names appear.

## Download and verify
- Download `DiskSpaceFinder.exe` and `SHA256.txt` from the [latest release](https://github.com/tt3214/DiskSpaceFinder/releases/latest).
- Check the file before running it: `(Get-FileHash .\DiskSpaceFinder.exe -Algorithm SHA256).Hash` must equal the value in `SHA256.txt`.
- Or build it yourself from this source with the .NET SDK: `dotnet build source -c Release`, and run the tests with `dotnet run -c Release --project tests`.
- The exe is not code-signed yet, so Windows SmartScreen may warn on first run.

## Repository layout
- `source/`: the app. `tests/`: dependency-free test runner. `docs/`: testing notes. `assets/`: icon and screenshots.
- `shared/`: the window, theme and button code that every NeatExe tool compiles into its exe (an identical copy is in each tool's repository).

## More free Windows tools
Part of **[NeatExe](https://neatexe.com)**, a collection of free, portable Windows tools. See the [full list of tools](https://github.com/tt3214/windows-utility-hub), each open source with checksummed releases.

Tool page with download and checksum: https://neatexe.com/tools/disk-space-finder

## Licence
[MIT](LICENSE).
