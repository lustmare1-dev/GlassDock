using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CustomDock;

internal static class WinApi
{
    public const int SW_HIDE = 0;
    public const int SW_SHOWNOACTIVATE = 4;
    public const int SW_SHOW = 5;
    public const int SW_MINIMIZE = 6;
    public const int SW_RESTORE = 9;

    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_APPWINDOW = 0x00040000;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int GWL_EXSTYLE = -20;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    public const int WM_CLOSE = 0x0010;
    public const int WM_GETICON = 0x007F;
    public const int WM_HOTKEY = 0x0312;
    public const int BM_CLICK = 0x00F5;

    public const int ICON_SMALL = 0;
    public const int ICON_BIG = 1;
    public const int ICON_SMALL2 = 2;
    public const int GCLP_HICON = -14;
    public const int GCLP_HICONSM = -34;

    public const uint GW_OWNER = 4;
    public const int DWMWA_CLOAKED = 14;

    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;

    private const uint ABM_GETSTATE = 0x00000004;
    private const uint ABM_SETSTATE = 0x0000000A;
    private const int ABS_AUTOHIDE = 0x00000001;

    private const uint LWA_ALPHA = 0x00000002;
    private const int NULLREGION = 1;

    private const byte VK_LWIN = 0x5B;
    private const byte VK_B = 0x42;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private static bool _taskbarStateSaved;
    private static IntPtr _originalTaskbarState = IntPtr.Zero;
    private static bool _mainExSaved;
    private static long _mainOriginalEx;
    private static bool _secExSaved;
    private static long _secOriginalEx;
    private static bool _trayFallbackOpen;
    private static DateTime _trayFallbackOpenedUtc = DateTime.MinValue;

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct MARGINS { public int Left, Right, Top, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    public enum QUERY_USER_NOTIFICATION_STATE
    {
        QUNS_NOT_PRESENT = 1, QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3,
        QUNS_PRESENTATION_MODE = 4, QUNS_ACCEPTS_NOTIFICATIONS = 5, QUNS_QUIET_TIME = 6, QUNS_APP = 7
    }

    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string? cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rc);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);
    [DllImport("user32.dll")] private static extern int GetWindowRgnBox(IntPtr hWnd, out RECT rc);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll", EntryPoint = "GetWindowLong")] private static extern IntPtr GetWindowLongPtr32(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
    public static long GetWindowLongPtr(IntPtr hWnd, int nIndex) => IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex).ToInt64() : GetWindowLongPtr32(hWnd, nIndex).ToInt64();
    [DllImport("user32.dll", EntryPoint = "SetWindowLong")] private static extern IntPtr SetWindowLongPtr32(IntPtr hWnd, int nIndex, IntPtr val);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr val);
    public static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, long val) => IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, new IntPtr(val)) : SetWindowLongPtr32(hWnd, nIndex, new IntPtr((int)val));
    [DllImport("user32.dll", EntryPoint = "GetClassLong")] private static extern IntPtr GetClassLongPtr32(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "GetClassLongPtr")] private static extern IntPtr GetClassLongPtr64(IntPtr hWnd, int nIndex);
    public static IntPtr GetClassLongPtr(IntPtr hWnd, int nIndex) => IntPtr.Size == 8 ? GetClassLongPtr64(hWnd, nIndex) : GetClassLongPtr32(hWnd, nIndex);
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    [DllImport("powrprof.dll", SetLastError = true)] public static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);
    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE state);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr proc, int flags, StringBuilder sb, ref int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr hObject);

    public static void EnableTransparency(IntPtr hwnd)
    {
        var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);
    }

    private static void CloakTaskbarWindow(IntPtr hwnd, ref bool savedEx, ref long origEx)
    {
        if (hwnd == IntPtr.Zero) return;
        if (!IsWindowVisible(hwnd)) ShowWindow(hwnd, SW_SHOW);

        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        if (!savedEx) { origEx = ex; savedEx = true; }

        long targetEx = ex | WS_EX_LAYERED | WS_EX_TRANSPARENT;
        if (ex != targetEx) SetWindowLongPtr(hwnd, GWL_EXSTYLE, targetEx);

        bool needAlpha = !GetLayeredWindowAttributes(hwnd, out _, out byte alpha, out uint flags)
                         || (flags & LWA_ALPHA) == 0 || alpha != 0;
        if (needAlpha) SetLayeredWindowAttributes(hwnd, 0, 0, LWA_ALPHA);

        if (GetWindowRgnBox(hwnd, out _) != NULLREGION)
        {
            IntPtr emptyRgn = CreateRectRgn(0, 0, 0, 0);
            if (emptyRgn != IntPtr.Zero && SetWindowRgn(hwnd, emptyRgn, true) == 0)
                DeleteObject(emptyRgn);
        }
    }

    private static void UncloakTaskbarWindow(IntPtr hwnd, bool savedEx, long origEx)
    {
        if (hwnd == IntPtr.Zero) return;
        SetWindowRgn(hwnd, IntPtr.Zero, true);
        SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);

        long currentEx = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        long restoreEx = savedEx ? origEx : (currentEx & ~(WS_EX_TRANSPARENT | WS_EX_LAYERED));
        if (currentEx != restoreEx) SetWindowLongPtr(hwnd, GWL_EXSTYLE, restoreEx);

        ShowWindow(hwnd, SW_SHOW);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    public static void HideTaskbar()
    {
        _trayFallbackOpen = false;
        IntPtr mainTray = FindWindow("Shell_TrayWnd", null);
        if (mainTray != IntPtr.Zero)
        {
            if (!IsWindowVisible(mainTray)) ShowWindow(mainTray, SW_SHOW);
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = mainTray };
            if (!_taskbarStateSaved)
            {
                _originalTaskbarState = SHAppBarMessage(ABM_GETSTATE, ref abd);
                _taskbarStateSaved = true;
            }
            abd.lParam = new IntPtr(ABS_AUTOHIDE);
            SHAppBarMessage(ABM_SETSTATE, ref abd);
            CloakTaskbarWindow(mainTray, ref _mainExSaved, ref _mainOriginalEx);
        }
        IntPtr sec = FindWindow("Shell_SecondaryTrayWnd", null);
        if (sec != IntPtr.Zero) CloakTaskbarWindow(sec, ref _secExSaved, ref _secOriginalEx);
    }

    public static void KeepTaskbarHidden(IntPtr dockHandle)
    {
        IntPtr mainTray = FindWindow("Shell_TrayWnd", null);
        if (_trayFallbackOpen)
        {
            if ((DateTime.UtcNow - _trayFallbackOpenedUtc).TotalMilliseconds > 800)
            {
                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero && fg != mainTray && fg != dockHandle)
                {
                    string cls = GetWindowClass(fg);
                    if (cls != "#32768" && cls != "NotifyIconOverflowWindow" && cls != "Windows.UI.Core.CoreWindow")
                    {
                        _trayFallbackOpen = false;
                        CloakTaskbarWindow(mainTray, ref _mainExSaved, ref _mainOriginalEx);
                    }
                }
            }
            return;
        }

        if (mainTray != IntPtr.Zero) CloakTaskbarWindow(mainTray, ref _mainExSaved, ref _mainOriginalEx);
        IntPtr sec = FindWindow("Shell_SecondaryTrayWnd", null);
        if (sec != IntPtr.Zero) CloakTaskbarWindow(sec, ref _secExSaved, ref _secOriginalEx);
    }

    public static void RestoreTaskbar()
    {
        _trayFallbackOpen = false;
        IntPtr mainTray = FindWindow("Shell_TrayWnd", null);
        if (mainTray != IntPtr.Zero)
        {
            UncloakTaskbarWindow(mainTray, _mainExSaved, _mainOriginalEx);
            if (_taskbarStateSaved)
            {
                var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = mainTray, lParam = _originalTaskbarState };
                SHAppBarMessage(ABM_SETSTATE, ref abd);
            }
        }
        IntPtr sec = FindWindow("Shell_SecondaryTrayWnd", null);
        if (sec != IntPtr.Zero) UncloakTaskbarWindow(sec, _secExSaved, _secOriginalEx);
    }

    public static void OpenStartMenu()
    {
        keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static void FocusSystemTray()
    {
        keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_B, 0, 0, UIntPtr.Zero);
        keybd_event(VK_B, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    public static bool IsTrayVisible()
    {
        IntPtr overflow = FindWindow("NotifyIconOverflowWindow", null);
        if (overflow != IntPtr.Zero && IsWindowVisible(overflow) && GetWindowRect(overflow, out RECT r))
        {
            if ((r.Right - r.Left) > 10 && (r.Bottom - r.Top) > 10)
                return true;
        }
        return _trayFallbackOpen;
    }

    public static void CloseSystemTray()
    {
        IntPtr overflow = FindWindow("NotifyIconOverflowWindow", null);
        if (overflow != IntPtr.Zero && IsWindowVisible(overflow))
            ShowWindow(overflow, SW_HIDE);

        if (_trayFallbackOpen)
        {
            _trayFallbackOpen = false;
            IntPtr mainTray = FindWindow("Shell_TrayWnd", null);
            if (mainTray != IntPtr.Zero)
                CloakTaskbarWindow(mainTray, ref _mainExSaved, ref _mainOriginalEx);
        }
    }

    public static async Task<bool> OpenSystemTrayAsync(int anchorX, int dockTopY)
    {
        IntPtr mainTray = FindWindow("Shell_TrayWnd", null);
        IntPtr trayNotify = mainTray != IntPtr.Zero ? FindWindowEx(mainTray, IntPtr.Zero, "TrayNotifyWnd", null) : IntPtr.Zero;
        IntPtr chevron = trayNotify != IntPtr.Zero ? FindWindowEx(trayNotify, IntPtr.Zero, "Button", null) : IntPtr.Zero;

        if (chevron != IntPtr.Zero)
        {
            PostMessage(chevron, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
            await Task.Delay(110);
        }

        IntPtr overflow = FindWindow("NotifyIconOverflowWindow", null);
        if (overflow != IntPtr.Zero && IsWindowVisible(overflow) && GetWindowRect(overflow, out RECT rect))
        {
            int w = rect.Right - rect.Left;
            int h = rect.Bottom - rect.Top;
            if (w > 10 && h > 10)
            {
                Rectangle screen = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
                int x = Math.Clamp(anchorX - w / 2, screen.Left + 8, screen.Right - w - 8);
                int y = Math.Max(screen.Top + 8, dockTopY - h - 10);
                SetWindowPos(overflow, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE);
                SetForegroundWindow(overflow);
                return true;
            }
        }

        if (mainTray != IntPtr.Zero)
        {
            _trayFallbackOpen = true;
            _trayFallbackOpenedUtc = DateTime.UtcNow;
            UncloakTaskbarWindow(mainTray, _mainExSaved, _mainOriginalEx);
            FocusSystemTray();
            return true;
        }
        return false;
    }

    public static string? GetProcessExePath(IntPtr hWnd)
    {
        GetWindowThreadProcessId(hWnd, out uint pid);
        if (pid == 0) return null;
        IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(hProc, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(hProc); }
    }

    public static string GetWindowTitle(IntPtr hWnd)
    {
        int len = GetWindowTextLength(hWnd);
        if (len <= 0) return string.Empty;
        var sb = new StringBuilder(len + 1);
        GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string GetWindowClass(IntPtr hWnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static bool IsFullscreenGameActive()
        => SHQueryUserNotificationState(out var state) == 0 && state == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN;

    public static void PowerAction(string action)
    {
        switch (action)
        {
            case "shutdown": Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
            case "restart": Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
            case "sleep": SetSuspendState(false, false, false); break;
            case "lock": LockWorkStation(); break;
        }
    }
}