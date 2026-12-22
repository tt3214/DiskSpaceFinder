using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DiskSpaceFinder.Core
{
    public enum EntryKind
    {
        Folder,
        File,
        /// <summary>All the smaller files of a folder, added together.</summary>
        OtherFiles,
    }

    public sealed class FileEntry
    {
        public string Name;
        public long Size;
    }

    /// <summary>One row in the list: a folder, a file, or the "smaller files" total.</summary>
    public sealed class Entry
    {
        public string Name;
        public string FullPath;
        public EntryKind Kind;
        public long Size;
        public double Percent;
        public long ItemCount;
        public bool Unreadable;
        public FolderNode Folder; // set for folders
    }

    /// <summary>
    /// A scanned folder. To keep memory small on a full drive, only the largest files of each folder are
    /// kept by name. The rest are added into <see cref="OtherFilesBytes"/>.
    /// </summary>
    public sealed class FolderNode
    {
        public string Name;
        public string Path;
        public FolderNode Parent;
        public bool Unreadable;
        public readonly List<FolderNode> Folders = new List<FolderNode>();
        public readonly List<FileEntry> Files = new List<FileEntry>();

        /// <summary>Total of everything inside, including subfolders.</summary>
        public long Size;
        /// <summary>Number of files inside, including subfolders.</summary>
        public long FileCount;
        /// <summary>Bytes of the files that sit directly in this folder (all of them).</summary>
        public long OwnFileBytes;
        public long OwnFileCount;
        /// <summary>Files directly in this folder that are not in <see cref="Files"/>.</summary>
        public long OtherFilesBytes;
        public long OtherFilesCount;

        public FolderNode(string name, string path, FolderNode parent)
        {
            Name = name;
            Path = path;
            Parent = parent;
        }

        /// <summary>Rows for the list, largest first.</summary>
        public List<Entry> GetEntries()
        {
            var list = new List<Entry>();
            foreach (var f in Folders)
                list.Add(new Entry
                {
                    Name = f.Name,
                    FullPath = f.Path,
                    Kind = EntryKind.Folder,
                    Size = f.Size,
                    Percent = SizeFormat.Percent(f.Size, Size),
                    ItemCount = f.FileCount,
                    Unreadable = f.Unreadable,
                    Folder = f,
                });
            foreach (var f in Files)
                list.Add(new Entry
                {
                    Name = f.Name,
                    FullPath = System.IO.Path.Combine(Path, f.Name),
                    Kind = EntryKind.File,
                    Size = f.Size,
                    Percent = SizeFormat.Percent(f.Size, Size),
                    ItemCount = 1,
                });
            if (OtherFilesCount > 0)
                list.Add(new Entry
                {
                    Name = "Smaller files in this folder",
                    FullPath = Path,
                    Kind = EntryKind.OtherFiles,
                    Size = OtherFilesBytes,
                    Percent = SizeFormat.Percent(OtherFilesBytes, Size),
                    ItemCount = OtherFilesCount,
                });
            return list
                .OrderByDescending(e => e.Size)
                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Folders from the scan root down to this one.</summary>
        public List<FolderNode> PathFromRoot()
        {
            var list = new List<FolderNode>();
            for (var n = this; n != null; n = n.Parent) list.Insert(0, n);
            return list;
        }
    }

    /// <summary>A single big file found anywhere in the scan.</summary>
    public sealed class BigFile
    {
        public string FullPath;
        public string Name;
        public string FolderPath;
        public long Size;
    }
}
