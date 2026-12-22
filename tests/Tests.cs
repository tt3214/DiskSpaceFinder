using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using DiskSpaceFinder.Core;

namespace DiskSpaceFinder.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static readonly List<string> Failures = new List<string>();
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static int Main()
        {
            var dir = Path.Combine(Path.GetTempPath(), "WUH-DiskSpaceFinder-Tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Formatting();
                Scanning(dir);
                Junction(dir);
                Unreadable(dir);
                Cancellation(dir);
                Drives();
                Sample();
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (Exception ex) { Console.WriteLine("Could not delete the temp folder: " + ex.Message); }
            }
            Console.WriteLine();
            Console.WriteLine($"{_passed} passed, {Failures.Count} failed");
            foreach (var f in Failures) Console.WriteLine("  FAIL " + f);
            return Failures.Count == 0 ? 0 : 1;
        }

        private static void Check(bool ok, string name)
        {
            if (ok) _passed++;
            else Failures.Add(name);
        }

        private static void Eq<T>(T expected, T actual, string name)
        {
            var ok = EqualityComparer<T>.Default.Equals(expected, actual);
            if (!ok) name += $" (expected {expected}, got {actual})";
            Check(ok, name);
        }

        private static void Skip(string why) => Console.WriteLine("  skipped: " + why);

        private static void Write(string path, int bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new byte[bytes]);
        }

        private static void Formatting()
        {
            Eq("0 bytes", SizeFormat.Format(0, Inv), "0 bytes");
            Eq("1 byte", SizeFormat.Format(1, Inv), "1 byte");
            Eq("1023 bytes", SizeFormat.Format(1023, Inv), "1023 bytes");
            Eq("1.0 KB", SizeFormat.Format(1024, Inv), "1 KB");
            Eq("1.5 KB", SizeFormat.Format(1536, Inv), "1.5 KB");
            Eq("1.5 MB", SizeFormat.Format(1572864, Inv), "1.5 MB");
            Eq("120 MB", SizeFormat.Format(120L * 1024 * 1024, Inv), "120 MB");
            Eq("2.0 GB", SizeFormat.Format(2L * 1024 * 1024 * 1024, Inv), "2 GB");
            Eq("1.0 TB", SizeFormat.Format(1L << 40, Inv), "1 TB");
            Eq("1.0 MB", SizeFormat.Format(1024 * 1024 - 1, Inv), "rounds up to the next unit");
            Eq("0 bytes", SizeFormat.Format(-5, Inv), "negative is zero");
            Eq("1,234 items", SizeFormat.Items(1234, Inv), "item count");
            Eq("1 item", SizeFormat.Items(1, Inv), "one item");

            Eq(50.0, SizeFormat.Percent(50, 100), "50 percent");
            Eq(0.0, SizeFormat.Percent(5, 0), "empty whole");
            Eq(100.0, SizeFormat.Percent(200, 100), "capped at 100");
            Eq("0 %", SizeFormat.FormatPercent(0), "0 %");
            Eq("<1 %", SizeFormat.FormatPercent(0.2), "tiny share");
            Eq("43 %", SizeFormat.FormatPercent(42.6), "rounds");
            Eq("100 %", SizeFormat.FormatPercent(100), "100 %");
            Eq("██████", SizeFormat.Bar(50), "half bar");
            Eq("█", SizeFormat.Bar(0.1), "tiny share still has one block");
            Eq("", SizeFormat.Bar(0), "empty bar");
            Eq("████████████", SizeFormat.Bar(100), "full bar");
        }

        private static void Scanning(string dir)
        {
            // root: a.bin 1000, big.bin 5000; sub1: c.bin 2000, deep/d.bin 3000; sub2: empty; sub3: 4 small files of 10
            var root = Path.Combine(dir, "tree");
            Write(Path.Combine(root, "a.bin"), 1000);
            Write(Path.Combine(root, "big.bin"), 5000);
            Write(Path.Combine(root, "sub1", "c.bin"), 2000);
            Write(Path.Combine(root, "sub1", "deep", "d.bin"), 3000);
            Directory.CreateDirectory(Path.Combine(root, "sub2"));
            for (var i = 0; i < 4; i++) Write(Path.Combine(root, "sub3", "s" + i + ".bin"), 10);

            var p = new ScanProgress();
            var r = DiskScanner.Scan(root, p, CancellationToken.None);
            Eq(11040L, r.TotalBytes, "total size");
            Eq(8L, r.FileCount, "file count");
            Eq(5L, r.FolderCount, "folder count (root, sub1, deep, sub2, sub3)");
            Eq(0L, r.UnreadableFolders, "nothing unreadable");
            Eq(8L + 4L, p.Items, "progress counts files and folders (8 files + 4 subfolders)");
            Eq(11040L, p.Bytes, "progress counts bytes");
            var sub1 = r.Root.Folders.First(f => f.Name == "sub1");
            Eq(5000L, sub1.Size, "sub1 size includes deep");
            Eq(3000L, sub1.Folders.Single().Size, "deep size");
            Eq(0L, r.Root.Folders.First(f => f.Name == "sub2").Size, "empty folder is zero");

            var entries = r.Root.GetEntries();
            Eq("big.bin", entries[0].Name, "largest first (file)");
            Eq("sub1", entries[1].Name, "then folder sub1 (5000 vs 5000: name order puts big.bin first)");
            Check(entries.Select(e => e.Size).SequenceEqual(entries.Select(e => e.Size).OrderByDescending(x => x)), "sorted by size, descending");
            var big = entries.First(e => e.Name == "big.bin");
            Check(Math.Abs(big.Percent - 5000 * 100.0 / 11040) < 0.0001, "percent of parent");
            Eq(EntryKind.File, big.Kind, "file kind");
            Eq(Path.Combine(root, "big.bin"), big.FullPath, "file full path");
            Eq(EntryKind.Folder, entries.First(e => e.Name == "sub1").Kind, "folder kind");
            Check(Math.Abs(entries.Sum(e => e.Percent) - 100) < 0.0001, "shares add up to 100");
            Eq("tree", r.Root.Name, "root name");
            Eq("deep", sub1.Folders.Single().Name, "child name");
            Eq(3, sub1.Folders.Single().PathFromRoot().Count, "path from root has three levels");
            Check(ReferenceEquals(sub1.Parent, r.Root), "parent link");

            var bigFiles = r.BiggestFiles;
            Eq("big.bin", bigFiles[0].Name, "biggest file first");
            Eq("d.bin", bigFiles[1].Name, "second biggest");
            Eq(8, bigFiles.Count, "all files listed when few");

            // Limits: keep only the 2 biggest files per folder; the rest are added together.
            var limited = DiskScanner.Scan(Path.Combine(root, "sub3"), null, CancellationToken.None, keepFilesPerFolder: 2, keepBiggest: 3);
            Eq(2, limited.Root.Files.Count, "only 2 files kept by name");
            Eq(2L, limited.Root.OtherFilesCount, "other files counted");
            Eq(20L, limited.Root.OtherFilesBytes, "other files bytes");
            Eq(40L, limited.Root.Size, "size still complete");
            var le = limited.Root.GetEntries();
            Eq(3, le.Count, "two files and one 'smaller files' row");
            var other = le.Single(x => x.Kind == EntryKind.OtherFiles);
            Eq(20L, other.Size, "smaller files row has their total");
            Eq(2L, other.ItemCount, "smaller files row counts them");
            Eq(2, limited.BiggestFiles.Count, "biggest list limited by what was kept");

            // A bigger tree: the global biggest list stays correct and limited.
            var many = Path.Combine(dir, "many");
            for (var f = 0; f < 6; f++)
                for (var i = 1; i <= 10; i++) Write(Path.Combine(many, "f" + f, "x" + i + ".bin"), f * 100 + i);
            var m = DiskScanner.Scan(many, null, CancellationToken.None, 50, 5);
            Eq(5, m.BiggestFiles.Count, "biggest list limited to 5");
            Eq(510L, m.BiggestFiles[0].Size, "largest of 60 files");
            Eq(506L, m.BiggestFiles[4].Size, "fifth largest");
            Check(m.BiggestFiles.Select(b => b.Size).SequenceEqual(new long[] { 510, 509, 508, 507, 506 }), "exact top five");

            // Scan root given with a trailing slash.
            var t = DiskScanner.Scan(root + Path.DirectorySeparatorChar, null, CancellationToken.None);
            Eq(11040L, t.TotalBytes, "trailing slash accepted");
            Eq("tree", t.Root.Name, "trailing slash removed from name");

            // Missing folder.
            try { DiskScanner.Scan(Path.Combine(dir, "nope"), null, CancellationToken.None); Check(false, "missing folder throws"); }
            catch (DirectoryNotFoundException) { Check(true, "missing folder throws"); }

            // The scan did not change anything.
            Eq(11040L, Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length), "scan left files unchanged");
        }

        private static void Junction(string dir)
        {
            var root = Path.Combine(dir, "junc");
            Write(Path.Combine(root, "real", "file.bin"), 700);
            var link = Path.Combine(root, "real", "loop");
            var other = Path.Combine(root, "other");
            Directory.CreateDirectory(other);
            var ok = RunCmd("mklink /J \"" + link + "\" \"" + root + "\"") && RunCmd("mklink /J \"" + Path.Combine(other, "again") + "\" \"" + Path.Combine(root, "real") + "\"");
            if (!ok) { Skip("could not create a junction"); return; }
            var r = DiskScanner.Scan(root, null, CancellationToken.None);
            Eq(700L, r.TotalBytes, "junction loop: counted once, no endless loop");
            Eq(2L, r.LinksSkipped, "two junctions skipped");
            // Remove the junctions only (never their targets).
            Directory.Delete(link);
            Directory.Delete(Path.Combine(other, "again"));
            Check(File.Exists(Path.Combine(root, "real", "file.bin")), "removing a junction leaves the real files");
        }

        private static bool RunCmd(string command)
        {
            try
            {
                var psi = new ProcessStartInfo("cmd.exe", "/c " + command) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    return p.ExitCode == 0;
                }
            }
            catch (Exception) { return false; }
        }

        private static void Unreadable(string dir)
        {
            var root = Path.Combine(dir, "locked");
            Write(Path.Combine(root, "open", "a.bin"), 100);
            Write(Path.Combine(root, "secret", "hidden.bin"), 900);
            var secret = Path.Combine(root, "secret");
            var user = Environment.UserDomainName + "\\" + Environment.UserName;
            var denied = RunCmd("icacls \"" + secret + "\" /deny \"" + user + "\":(OI)(CI)(F)");
            if (!denied) { Skip("could not deny access to a test folder"); return; }
            try
            {
                var r = DiskScanner.Scan(root, null, CancellationToken.None);
                Eq(100L, r.TotalBytes, "unreadable folder is skipped, the rest is counted");
                Eq(1L, r.UnreadableFolders, "unreadable folder counted");
                var node = r.Root.Folders.First(f => f.Name == "secret");
                Check(node.Unreadable, "unreadable folder is marked");
                Check(r.Root.GetEntries().First(e => e.Name == "secret").Unreadable, "entry shows unreadable");
            }
            finally
            {
                RunCmd("icacls \"" + secret + "\" /remove:d \"" + user + "\"");
            }
        }

        private static void Cancellation(string dir)
        {
            var root = Path.Combine(dir, "cancel");
            for (var f = 0; f < 60; f++)
                for (var i = 0; i < 50; i++) Write(Path.Combine(root, "d" + f, "x" + i + ".bin"), 1);

            var pre = new CancellationTokenSource();
            pre.Cancel();
            try { DiskScanner.Scan(root, null, pre.Token); Check(false, "already-cancelled scan throws"); }
            catch (OperationCanceledException) { Check(true, "already-cancelled scan throws"); }

            // Cancel from another thread as soon as the scan has counted a few items.
            var cts = new CancellationTokenSource();
            var progress = new ScanProgress();
            var worker = new Thread(() =>
            {
                while (progress.Items < 10) Thread.SpinWait(50);
                cts.Cancel();
            });
            worker.Start();
            var cancelled = false;
            try { DiskScanner.Scan(root, progress, cts.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            worker.Join();
            Check(cancelled, "scan stops when cancelled part way");
            Check(progress.Items < 3060, "cancelled scan did not read everything");
        }

        private static void Drives()
        {
            var space = DriveSpace.For(Path.GetTempPath());
            Check(space != null && space.Total > 0 && space.Free >= 0 && space.Free <= space.Total, "drive space of the temp drive");
            Check(space != null && space.UsedPercent >= 0 && space.UsedPercent <= 100, "used percent in range");
            Check(DriveSpace.For(@"\\no-such-server\share") == null, "network path gives no drive space");
            Check(DriveSpace.ScannableDrives().Count > 0, "at least one drive listed");
        }

        private static void Sample()
        {
            var s = SampleData.Build();
            Check(s.TotalBytes > 0 && s.Root.Size == s.Root.GetEntries().Sum(e => e.Size), "sample totals add up");
            Check(s.BiggestFiles.Count > 0 && s.BiggestFiles[0].Size >= s.BiggestFiles.Last().Size, "sample biggest files sorted");
            Check(!s.Root.Path.Contains("Users\\" + Environment.UserName), "sample holds no real user name");
        }
    }
}
