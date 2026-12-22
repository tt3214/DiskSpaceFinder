using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;

namespace DiskSpaceFinder.Core
{
    /// <summary>Live numbers the screen can read while a scan runs on another thread.</summary>
    public sealed class ScanProgress
    {
        private long _items;
        private long _unreadable;
        private long _bytes;
        public long Items => Interlocked.Read(ref _items);
        public long UnreadableFolders => Interlocked.Read(ref _unreadable);
        public long Bytes => Interlocked.Read(ref _bytes);
        public volatile string CurrentFolder = "";
        internal void AddItem() => Interlocked.Increment(ref _items);
        internal void AddUnreadable() => Interlocked.Increment(ref _unreadable);
        internal void AddBytes(long n) => Interlocked.Add(ref _bytes, n);
    }

    public sealed class ScanResult
    {
        public FolderNode Root;
        /// <summary>Folders that could not be opened or listed (for example access denied).</summary>
        public long UnreadableFolders;
        /// <summary>Junctions and symbolic links that were not followed.</summary>
        public long LinksSkipped;
        public long FileCount;
        public long FolderCount;
        public long TotalBytes => Root == null ? 0 : Root.Size;
        /// <summary>The largest files anywhere in the scan, biggest first.</summary>
        public List<BigFile> BiggestFiles = new List<BigFile>();
    }

    /// <summary>
    /// Reads folder sizes. Read-only: it only lists folders and reads file sizes.
    /// Folders it cannot read are counted and skipped. Junctions and symbolic links are not followed,
    /// so loops and double counting cannot happen.
    /// </summary>
    public static class DiskScanner
    {
        public static ScanResult Scan(string path, ScanProgress progress, CancellationToken token,
            int keepFilesPerFolder = 50, int keepBiggest = 100)
        {
            var full = NormaliseRoot(path);
            if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The folder was not found.");
            progress = progress ?? new ScanProgress();
            var di = new DirectoryInfo(full);
            var name = di.Parent == null ? full : di.Name;
            var root = new FolderNode(name, full, null);
            var ctx = new Context
            {
                Progress = progress,
                Token = token,
                KeepPerFolder = Math.Max(1, keepFilesPerFolder),
                KeepBiggest = Math.Max(1, keepBiggest),
            };
            ScanFolder(di, root, ctx);
            ctx.Biggest.Sort((a, b) => b.Size.CompareTo(a.Size));
            if (ctx.Biggest.Count > ctx.KeepBiggest) ctx.Biggest.RemoveRange(ctx.KeepBiggest, ctx.Biggest.Count - ctx.KeepBiggest);
            return new ScanResult
            {
                Root = root,
                UnreadableFolders = ctx.Unreadable,
                LinksSkipped = ctx.Links,
                FileCount = root.FileCount,
                FolderCount = ctx.Folders,
                BiggestFiles = ctx.Biggest,
            };
        }

        private sealed class Context
        {
            public ScanProgress Progress;
            public CancellationToken Token;
            public int KeepPerFolder;
            public int KeepBiggest;
            public long Unreadable;
            public long Links;
            public long Folders;
            public readonly List<BigFile> Biggest = new List<BigFile>();
            public long BiggestFloor; // smallest size worth keeping once the list is full
        }

        private static string NormaliseRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("No folder given.");
            var full = Path.GetFullPath(path.Trim());
            var root = Path.GetPathRoot(full);
            if (!string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return full;
        }

        private static bool IsReadProblem(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException ||
            ex is ArgumentException || ex is NotSupportedException;

        private static void ScanFolder(DirectoryInfo dir, FolderNode node, Context ctx)
        {
            ctx.Token.ThrowIfCancellationRequested();
            ctx.Folders++;
            ctx.Progress.CurrentFolder = node.Path;
            var subDirs = new List<DirectoryInfo>();
            var files = new List<FileEntry>();

            IEnumerator<FileSystemInfo> en = null;
            try
            {
                en = dir.EnumerateFileSystemInfos().GetEnumerator();
            }
            catch (Exception ex) when (IsReadProblem(ex))
            {
                MarkUnreadable(node, ctx);
            }

            if (en != null)
            {
                using (en)
                {
                    while (true)
                    {
                        ctx.Token.ThrowIfCancellationRequested();
                        FileSystemInfo info;
                        try
                        {
                            if (!en.MoveNext()) break;
                            info = en.Current;
                        }
                        catch (Exception ex) when (IsReadProblem(ex))
                        {
                            MarkUnreadable(node, ctx); // listing stopped part way: keep what was read
                            break;
                        }
                        try
                        {
                            var attrs = info.Attributes;
                            if ((attrs & FileAttributes.Directory) != 0)
                            {
                                if ((attrs & FileAttributes.ReparsePoint) != 0) { ctx.Links++; continue; }
                                subDirs.Add((DirectoryInfo)info);
                            }
                            else
                            {
                                var length = ((FileInfo)info).Length;
                                files.Add(new FileEntry { Name = info.Name, Size = length });
                                ctx.Progress.AddItem();
                                ctx.Progress.AddBytes(length);
                            }
                        }
                        catch (Exception ex) when (IsReadProblem(ex))
                        {
                            // One odd file must not stop the scan. It is simply not counted.
                        }
                    }
                }
            }

            AddFiles(node, files, ctx);

            foreach (var sub in subDirs)
            {
                ctx.Token.ThrowIfCancellationRequested();
                ctx.Progress.AddItem();
                var child = new FolderNode(sub.Name, sub.FullName, node);
                node.Folders.Add(child);
                ScanFolder(sub, child, ctx);
            }

            node.Size = node.OwnFileBytes + node.Folders.Sum(f => f.Size);
            node.FileCount = node.OwnFileCount + node.Folders.Sum(f => f.FileCount);
        }

        private static void MarkUnreadable(FolderNode node, Context ctx)
        {
            if (node.Unreadable) return;
            node.Unreadable = true;
            ctx.Unreadable++;
            ctx.Progress.AddUnreadable();
        }

        private static void AddFiles(FolderNode node, List<FileEntry> files, Context ctx)
        {
            node.OwnFileCount = files.Count;
            node.OwnFileBytes = files.Sum(f => f.Size);
            files.Sort((a, b) => b.Size.CompareTo(a.Size));
            var keep = Math.Min(files.Count, ctx.KeepPerFolder);
            for (var i = 0; i < keep; i++) node.Files.Add(files[i]);
            for (var i = keep; i < files.Count; i++)
            {
                node.OtherFilesBytes += files[i].Size;
                node.OtherFilesCount++;
            }
            // Candidates for the "biggest files" list.
            var full = ctx.Biggest.Count >= ctx.KeepBiggest;
            foreach (var f in node.Files)
            {
                if (full && f.Size <= ctx.BiggestFloor) break; // files are sorted, so the rest are smaller
                ctx.Biggest.Add(new BigFile { Name = f.Name, FolderPath = node.Path, FullPath = Path.Combine(node.Path, f.Name), Size = f.Size });
                if (ctx.Biggest.Count >= ctx.KeepBiggest * 2)
                {
                    ctx.Biggest.Sort((a, b) => b.Size.CompareTo(a.Size));
                    ctx.Biggest.RemoveRange(ctx.KeepBiggest, ctx.Biggest.Count - ctx.KeepBiggest);
                    ctx.BiggestFloor = ctx.Biggest[ctx.KeepBiggest - 1].Size;
                    full = true;
                }
            }
        }
    }

    /// <summary>Total and free space of a drive.</summary>
    public sealed class DriveSpace
    {
        public long Total;
        public long Free;
        public long Used => Math.Max(0, Total - Free);
        public double UsedPercent => SizeFormat.Percent(Used, Total);

        /// <summary>Null when the drive cannot be read (for example a network path).</summary>
        public static DriveSpace For(string path)
        {
            try
            {
                var root = Path.GetPathRoot(Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root) || root.StartsWith("\\\\")) return null;
                var d = new DriveInfo(root);
                if (!d.IsReady) return null;
                return new DriveSpace { Total = d.TotalSize, Free = d.AvailableFreeSpace };
            }
            catch (Exception ex) when (IsReadProblem2(ex))
            {
                return null;
            }
        }

        private static bool IsReadProblem2(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException;

        /// <summary>Drives that can be scanned: fixed and removable drives that are ready.</summary>
        public static List<string> ScannableDrives()
        {
            var list = new List<string>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                            list.Add(d.RootDirectory.FullName);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            return list;
        }
    }
}
