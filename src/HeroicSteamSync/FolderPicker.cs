using System.Runtime.InteropServices;

namespace HeroicSteamSync;

/// <summary>
/// The Windows "Browse for folder" window, so you can pick where a game is installed with the mouse.
/// Plain Win32 calls (SHBrowseForFolderW) and no COM interfaces, so it still works in the trimmed single-file exe.
/// </summary>
internal static class FolderPicker
{
    /// <summary>
    /// Shows the window with <paramref name="initial"/> selected and returns the folder you chose, or null when you
    /// pressed Cancel or the window can't be shown (not Windows, no desktop).
    /// </summary>
    public static string? Pick(string title, string initial)
    {
        if (!OperatingSystem.IsWindows()) return null;
        string? result = null;
        // The window needs a single-threaded apartment; a console app's main thread isn't one.
        var thread = new Thread(() =>
        {
            try { result = Show(title, initial); }
            catch { result = null; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

    private static string? Show(string title, string initial)
    {
        OleInitialize(IntPtr.Zero); // needed for the resizable window with the "Make New Folder" button
        BrowseCallback callback = (hwnd, msg, lParam, data) =>
        {
            if (msg == BFFM_INITIALIZED && Directory.Exists(initial))
                SendMessageW(hwnd, BFFM_SETSELECTIONW, (IntPtr)1, initial);
            return 0;
        };
        var info = new BROWSEINFOW
        {
            hwndOwner = GetConsoleWindow(),
            lpszTitle = title,
            ulFlags = BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE | BIF_EDITBOX | BIF_VALIDATE,
            lpfn = callback,
        };
        IntPtr pidl = SHBrowseForFolderW(ref info);
        GC.KeepAlive(callback);
        if (pidl == IntPtr.Zero) return null; // Cancel
        try
        {
            var buf = new char[32768]; // long paths
            return SHGetPathFromIDListEx(pidl, buf, buf.Length, 0) ? new string(buf, 0, Array.IndexOf(buf, '\0')) : null;
        }
        finally { CoTaskMemFree(pidl); }
    }

    private const uint BIF_RETURNONLYFSDIRS = 0x0001, BIF_EDITBOX = 0x0010, BIF_VALIDATE = 0x0020, BIF_NEWDIALOGSTYLE = 0x0040;
    private const uint BFFM_INITIALIZED = 1, BFFM_SETSELECTIONW = 0x0400 + 103;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int BrowseCallback(IntPtr hwnd, uint msg, IntPtr lParam, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BROWSEINFOW
    {
        public IntPtr hwndOwner;
        public IntPtr pidlRoot;
        public IntPtr pszDisplayName;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszTitle;
        public uint ulFlags;
        public BrowseCallback lpfn;
        public IntPtr lParam;
        public int iImage;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHBrowseForFolderW(ref BROWSEINFOW info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHGetPathFromIDListEx(IntPtr pidl, [Out] char[] path, int cchPath, int flags);

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(IntPtr reserved);

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr ptr);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, string lParam);
}
