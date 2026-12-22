# Disk Space Finder: testing record

Only results that were actually observed are recorded here.

## Environment
| | |
|---|---|
| OS | Windows 11 Home 26H2 (build 26300) |
| Date | 2026-12-20 |

## Automated tests
`cd tests; dotnet run -c Release`: 81 passed, 0 failed (run three times in a row, same result; the release build also runs them).
- Size text (bytes to TB, rounding up to the next unit, negatives), percentages, percent text, text bars, item counts.
- Scanning a temporary tree with known sizes: total, file and folder counts, nested folders, empty folder, sorting largest first, share of parent adding up to 100 %, parent links, trailing slash, missing folder, scan leaves files unchanged.
- Limits: only the biggest files per folder are kept by name, the rest are added together; the global biggest-files list is exact when limited.
- A junction loop (created with `mklink /J`, no administrator needed): counted once, two links skipped, no endless loop.
- A folder with access denied (set with `icacls`, then restored): skipped, counted, marked as unreadable, the rest still counted.
- Cancellation: an already cancelled scan stops at once; a scan cancelled from another thread stops part way.
- Drive space of the temp drive, a network path gives none, drive list. Sample data adds up and holds no real user name.
- Tests create and remove their own temporary folders only.

## Real app checks (2026-12-20, real window)
- [x] `--scan=C:\Windows\Web`: finished in 0.1 s with 42 files and 31.0 MB. PowerShell `Get-ChildItem -Recurse -File` gave 42 files and 32,500,951 bytes (31.0 MB): the same.
- [x] Scan of the whole C: drive (about 288 GB, 664,352 files) finished in 62 seconds, without administrator rights. It reported 103 folders could not be read and 68 links not followed. The drive showed 296 GB used, the scan found 288 GB.
- [x] Results list sorted largest first with sizes, shares and bars; drive total, used and free shown at the top.
- [x] Light and dark screenshots of the release exe (made-up sample data) checked by eye for clipping.
- Note: the real-drive and real-folder checks used the build just before the final release build (only a focus change and a column width change came after). The final release exe was run with `WUH_SAMPLE=1` only.

## Not yet tested
- [ ] Clicking in the real window: double-click into a folder, Up, Backspace, Biggest files, Open in Explorer, Cancel during a scan, Choose folder. (The screenshot tool cannot click.)
- [ ] Scanning a network drive, a removable drive, or a drive with very long paths (over 260 characters).
- [ ] OneDrive online-only files.
- [ ] Windows 10. High DPI (150 % and above). Screen readers.
