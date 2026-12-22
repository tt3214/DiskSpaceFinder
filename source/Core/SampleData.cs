namespace DiskSpaceFinder.Core
{
    /// <summary>Made-up results for website screenshots (WUH_SAMPLE=1). Nothing here comes from a real PC.</summary>
    public static class SampleData
    {
        private const long MB = 1024L * 1024;
        private const long GB = 1024L * MB;

        public static ScanResult Build()
        {
            var root = new FolderNode("C:\\", "C:\\", null);
            var users = Folder(root, "Users");
            var sam = Folder(users, "Sample User");
            var downloads = Folder(sam, "Downloads");
            Files(downloads, ("Windows-install-disk.iso", 5 * GB + 200 * MB), ("holiday-videos.zip", 3 * GB + 800 * MB), ("setup-installer.exe", 640 * MB));
            Other(downloads, 120, 900 * MB);
            var videos = Folder(sam, "Videos");
            Files(videos, ("birthday-2025.mp4", 2 * GB + 300 * MB), ("trip-recording.mp4", 1 * GB + 500 * MB));
            Other(videos, 14, 600 * MB);
            var docs = Folder(sam, "Documents");
            Other(docs, 1800, 2 * GB + 100 * MB);
            var pics = Folder(sam, "Pictures");
            Other(pics, 5200, 6 * GB + 300 * MB);
            var appdata = Folder(sam, "AppData");
            Other(appdata, 24000, 9 * GB + 700 * MB);

            var win = Folder(root, "Windows");
            var sys32 = Folder(win, "System32");
            Other(sys32, 4800, 5 * GB + 100 * MB);
            var winsxs = Folder(win, "WinSxS");
            Other(winsxs, 62000, 7 * GB + 500 * MB);
            Other(win, 9000, 4 * GB);
            var pf = Folder(root, "Program Files");
            Other(pf, 40000, 18 * GB + 200 * MB);
            var pf86 = Folder(root, "Program Files (x86)");
            Other(pf86, 21000, 9 * GB + 800 * MB);
            var pd = Folder(root, "ProgramData");
            Other(pd, 8000, 3 * GB + 400 * MB);
            Files(root, ("pagefile.sys", 6 * GB), ("hiberfil.sys", 3 * GB + 300 * MB), ("swapfile.sys", 256 * MB));
            var locked = Folder(root, "System Volume Information");
            locked.Unreadable = true;

            Total(root);
            var result = new ScanResult { Root = root, UnreadableFolders = 12, LinksSkipped = 7, FolderCount = 31000, FileCount = root.FileCount };
            AddBig(result, root);
            result.BiggestFiles.Sort((a, b) => b.Size.CompareTo(a.Size));
            return result;
        }

        public static DriveSpace Drive() => new DriveSpace { Total = 476 * GB, Free = 214 * GB };

        private static FolderNode Folder(FolderNode parent, string name)
        {
            var f = new FolderNode(name, System.IO.Path.Combine(parent.Path, name), parent);
            parent.Folders.Add(f);
            return f;
        }

        private static void Files(FolderNode n, params (string, long)[] files)
        {
            foreach (var (name, size) in files)
            {
                n.Files.Add(new FileEntry { Name = name, Size = size });
                n.OwnFileBytes += size;
                n.OwnFileCount++;
            }
        }

        private static void Other(FolderNode n, long count, long bytes)
        {
            n.OtherFilesCount += count;
            n.OtherFilesBytes += bytes;
            n.OwnFileBytes += bytes;
            n.OwnFileCount += count;
        }

        private static void Total(FolderNode n)
        {
            long size = n.OwnFileBytes, count = n.OwnFileCount;
            foreach (var f in n.Folders)
            {
                Total(f);
                size += f.Size;
                count += f.FileCount;
            }
            n.Size = size;
            n.FileCount = count;
        }

        private static void AddBig(ScanResult r, FolderNode n)
        {
            foreach (var f in n.Files)
                r.BiggestFiles.Add(new BigFile { Name = f.Name, FolderPath = n.Path, FullPath = System.IO.Path.Combine(n.Path, f.Name), Size = f.Size });
            foreach (var c in n.Folders) AddBig(r, c);
        }
    }
}
