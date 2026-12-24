using System.Runtime.InteropServices;

namespace Island.Lab.Platform;

/// <summary>Which processes are running, and who started whom.</summary>
public static class Processes
{
    /// <summary>Each running process's parent (the parent may have exited since, and its pid been reused).</summary>
    public static Dictionary<int, int> Parents()
    {
        var map = new Dictionary<int, int>();
        var snap = CreateToolhelp32Snapshot(2 /* TH32CS_SNAPPROCESS */, 0);
        if (snap == -1) return map;
        try
        {
            var e = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (Process32FirstW(snap, ref e))
                do map[(int)e.th32ProcessID] = (int)e.th32ParentProcessID;
                while (Process32NextW(snap, ref e));
        }
        finally { CloseHandle(snap); }
        return map;
    }

    /// <summary>
    /// The process is still running (and, when <paramref name="startFileTime"/> is given, it is the same one:
    /// pids get reused). One cheap system call, where System.Diagnostics.Process lists every process first.
    /// </summary>
    public static bool Alive(int pid, long? startFileTime = null)
    {
        var h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, (uint)pid);
        if (h == 0) return false;
        try
        {
            if (!GetProcessTimes(h, out long created, out long exited, out _, out _)) return false;
            if (exited != 0 && GetExitCodeProcess(h, out uint code) && code != 259 /* STILL_ACTIVE */) return false;
            return startFileTime is not { } ft || Math.Abs(created - ft) <= 20_000_000;
        }
        finally { CloseHandle(h); }
    }

    [DllImport("kernel32")] static extern bool GetExitCodeProcess(nint h, out uint code);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32W
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public nint th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32")] static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(nint snap, ref PROCESSENTRY32W e);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32NextW(nint snap, ref PROCESSENTRY32W e);
    [DllImport("kernel32")] static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32")] static extern bool GetProcessTimes(nint h, out long created, out long exited, out long kernel, out long user);
}
