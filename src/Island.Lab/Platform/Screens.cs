using System.Runtime.InteropServices;
using static Island.Lab.Platform.Native;

namespace Island.Lab.Platform;

/// <summary>One screen: a name for it that stays the same after a restart, where it is and how big things are on it.</summary>
sealed record Screen(string Id, nint Handle, RECT Bounds, float Scale, bool Primary);

/// <summary>The screens connected right now: the main one first, then from left to right.</summary>
static class Screens
{
    /// <summary>Dev (demo word "screen x,y,w,h,scale"): a pretend screen, to check a move without a second monitor.</summary>
    public static Screen? Fake;

    public static IReadOnlyList<Screen> All { get; private set; } = [];

    public static void Refresh()
    {
        var list = new List<Screen>();
        EnumDisplayMonitors(0, 0, (mon, _, _, _) =>
        {
            var mi = new MONITORINFOEXW { cbSize = (uint)Marshal.SizeOf<MONITORINFOEXW>() };
            if (!GetMonitorInfoW(mon, ref mi)) return true;
            var dd = new DISPLAY_DEVICEW { cb = (uint)Marshal.SizeOf<DISPLAY_DEVICEW>() };
            // (the path of the monitor itself: "\\.\DISPLAY2" can belong to another one after a restart)
            string id = EnumDisplayDevicesW(mi.szDevice, 0, ref dd, 1 /* EDD_GET_DEVICE_INTERFACE_NAME */) && dd.DeviceID.Length > 0 ? dd.DeviceID : mi.szDevice;
            float scale = GetDpiForMonitor(mon, 0 /* MDT_EFFECTIVE_DPI */, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96f : 1;
            list.Add(new Screen(id, mon, mi.rcMonitor, scale, (mi.dwFlags & 1) != 0));
            return true;
        }, 0);
        if (Fake != null) list.Add(Fake);
        All = list.OrderByDescending(s => s.Primary).ThenBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ToList();
    }

    /// <summary>The screen you chose, or the main one while yours is not connected. Null when Windows reports none (it is switching).</summary>
    public static Screen? Pick(string id) => All.FirstOrDefault(s => s.Id == id) ?? All.FirstOrDefault();

    delegate bool MonitorProc(nint mon, nint dc, nint rect, nint data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEXW
    {
        public uint cbSize; public RECT rcMonitor, rcWork; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICEW
    {
        public uint cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [DllImport("user32")] static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint data);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(nint mon, ref MONITORINFOEXW mi);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string device, uint index, ref DISPLAY_DEVICEW d, uint flags);
    [DllImport("shcore")] static extern int GetDpiForMonitor(nint mon, int type, out uint x, out uint y);
}
