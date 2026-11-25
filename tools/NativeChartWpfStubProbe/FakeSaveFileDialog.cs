// Test-only file-dialog stand-in; no real UI or Windows filesystem dialog.
using System.Windows;

namespace Microsoft.Win32
{
    public sealed class SaveFileDialog
    {
        public static string NextPath { get; set; }
        public static bool? NextResult { get; set; }
        public string Title { get; set; }
        public string Filter { get; set; }
        public string FileName { get; set; }
        public bool? ShowDialog(Window owner)
        {
            if (NextPath != null) FileName = NextPath;
            return NextResult;
        }
    }
}
