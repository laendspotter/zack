// ordner, die nicht überall am gleichen platz liegen
using System;
using System.IO;
using System.Runtime.InteropServices;

public static class Ordner
{
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([In] ref Guid id, uint flags, IntPtr token, out IntPtr path);

    // selbst gewählt, sonst der echte windows-downloads-ordner (auch wenn er auf eine andere platte verschoben ist)
    public static string Downloads
    {
        get
        {
            var own = Config.Get("downloads-ordner", "");
            return own.Length > 0 && Directory.Exists(own) ? own : WindowsDownloads;
        }
    }

    public static string WindowsDownloads
    {
        get
        {
            var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr p;
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out p) == 0)
            {
                var path = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                return path;
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }
}
