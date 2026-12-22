using System;
using DiskSpaceFinder.UI;
using WUH.Shared;

namespace DiskSpaceFinder
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args) => UtilityForm.RunApp("Disk Space Finder", () => new MainForm(args));
    }
}
