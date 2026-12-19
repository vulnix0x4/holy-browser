using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HolyBrowser;

// Resolve only the process holding this profile's lock, even after the dashboard restarts.
internal static class BrowserWindow
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Owner
    {
        public int Pid;
        public System.Runtime.InteropServices.ComTypes.FILETIME Started;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string App;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
        public uint Type, Status, Session;
        public int Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint session, int flags, System.Text.StringBuilder key);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint session, uint count, string[] files, uint processes, IntPtr apps, uint services, IntPtr names);
    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] Owner[] owners, out uint reason);
    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint session);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr handle, int command);

    public static IntPtr Find(string profile, string executable)
    {
        if (RmStartSession(out var session, 0, new System.Text.StringBuilder(33)) != 0) return IntPtr.Zero;
        try
        {
            if (RmRegisterResources(session, 1, [Path.Combine(profile, "parent.lock")], 0, 0, 0, 0) != 0) return 0;
            uint count = 16;
            var owners = new Owner[count];
            if (RmGetList(session, out _, ref count, owners, out _) != 0) return 0;
            foreach (var owner in owners.Take((int)count))
            {
                try
                {
                    using var process = Process.GetProcessById(owner.Pid);
                    if (process.MainModule?.FileName.Equals(executable, StringComparison.OrdinalIgnoreCase) == true
                        && process.MainWindowHandle != 0) return process.MainWindowHandle;
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            return 0;
        }
        finally { RmEndSession(session); }
    }

    public static bool Focus(IntPtr handle)
    {
        if (handle == 0) return false;
        if (IsIconic(handle)) ShowWindowAsync(handle, 9);
        return SetForegroundWindow(handle);
    }
}
