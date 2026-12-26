using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace CustomDock;

internal sealed class TrayIconDto
{
    public long Hwnd { get; set; }
    public uint Uid { get; set; }
    public uint Callback { get; set; }
    public uint Version { get; set; }
    public string Tooltip { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
}

internal static class TrayManager
{
    private const uint PROCESS_VM_ALL = 0x0008 | 0x0010 | 0x0020;
    private const uint MEM_ALLOC = 0x1000 | 0x2000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READWRITE = 0x04;

    private const int TB_GETBUTTON = 0x0417;
    private const int TB_BUTTONCOUNT = 0x0418;
    private const int TB_GETBUTTONTEXTW = 0x044B;
    private const byte TBSTATE_HIDDEN = 0x08;

    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_CONTEXTMENU = 0x007B;
    private const int NIN_SELECT = 0x0400;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(
        IntPtr proc, IntPtr addr, nuint size, uint type, uint prot);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(
        IntPtr proc, IntPtr addr, nuint size, uint type);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(
        IntPtr proc, IntPtr addr, byte[] buf, nuint size, out nuint read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr obj);

    [DllImport("user32.dll")]
    private static extern IntPtr CopyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint pid);

    public static List<TrayIconDto> GetTrayIcons()
    {
        var items = new List<TrayIconDto>();
        var seen = new HashSet<(long, uint)>();
        foreach (IntPtr tb in FindTrayToolbars())
            ReadToolbar(tb, items, seen);
        return items;
    }

    private static IEnumerable<IntPtr> FindTrayToolbars()
    {
        IntPtr mainTray = WinApi.FindWindow("Shell_TrayWnd", null);
        if (mainTray != IntPtr.Zero)
        {
            IntPtr tn = WinApi.FindWindowEx(mainTray, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tn != IntPtr.Zero)
            {
                IntPtr sp = WinApi.FindWindowEx(tn, IntPtr.Zero, "SysPager", null);
                IntPtr tb = sp != IntPtr.Zero
                    ? WinApi.FindWindowEx(sp, IntPtr.Zero, "ToolbarWindow32", null)
                    : WinApi.FindWindowEx(tn, IntPtr.Zero, "ToolbarWindow32", null);
                if (tb != IntPtr.Zero) yield return tb;
            }
        }

        IntPtr ov = WinApi.FindWindow("NotifyIconOverflowWindow", null);
        if (ov != IntPtr.Zero)
        {
            IntPtr tb = WinApi.FindWindowEx(ov, IntPtr.Zero, "ToolbarWindow32", null);
            if (tb != IntPtr.Zero) yield return tb;
        }
    }

    private static void ReadToolbar(
        IntPtr toolbar, List<TrayIconDto> items, HashSet<(long, uint)> seen)
    {
        if (IntPtr.Size != 8) return;
        WinApi.GetWindowThreadProcessId(toolbar, out uint pid);
        if (pid == 0) return;

        IntPtr hProc = OpenProcess(PROCESS_VM_ALL, false, pid);
        if (hProc == IntPtr.Zero) return;

        IntPtr remoteBuf = IntPtr.Zero;
        try
        {
            IntPtr sent = WinApi.SendMessageTimeout(
                toolbar, TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero, 2, 200, out IntPtr cntPtr);
            if (sent == IntPtr.Zero) return;

            int count = cntPtr.ToInt32();
            if (count <= 0 || count > 200) return;

            remoteBuf = VirtualAllocEx(hProc, IntPtr.Zero, 2048, MEM_ALLOC, PAGE_READWRITE);
            if (remoteBuf == IntPtr.Zero) return;

            byte[] btnBuf = new byte[32];
            byte[] trayBuf = new byte[32];
            byte[] textBuf = new byte[512];

            for (int i = 0; i < count; i++)
            {
                IntPtr res = WinApi.SendMessageTimeout(
                    toolbar, TB_GETBUTTON, new IntPtr(i), remoteBuf, 2, 120, out IntPtr ok);
                if (res == IntPtr.Zero || ok == IntPtr.Zero) continue;

                if (!ReadProcessMemory(hProc, remoteBuf, btnBuf, (nuint)btnBuf.Length, out _))
                    continue;

                int idCommand = BitConverter.ToInt32(btnBuf, 4);
                if ((btnBuf[8] & TBSTATE_HIDDEN) != 0) continue;

                long dwData = BitConverter.ToInt64(btnBuf, 16);
                long iString = BitConverter.ToInt64(btnBuf, 24);
                if (dwData == 0) continue;

                if (!ReadProcessMemory(hProc, new IntPtr(dwData), trayBuf, (nuint)trayBuf.Length, out _))
                    continue;

                IntPtr targetHwnd = new(BitConverter.ToInt64(trayBuf, 0));
                uint uID = BitConverter.ToUInt32(trayBuf, 8);
                uint uCallback = BitConverter.ToUInt32(trayBuf, 12);
                uint uVersion = BitConverter.ToUInt32(trayBuf, 20);
                IntPtr hIcon = new(BitConverter.ToInt64(trayBuf, 24));

                if (targetHwnd == IntPtr.Zero || !IsWindow(targetHwnd)) continue;
                if (!seen.Add((targetHwnd.ToInt64(), uID))) continue;

                string tip = ReadButtonText(toolbar, hProc, remoteBuf, idCommand, iString, textBuf);
                string? exe = WinApi.GetProcessExePath(targetHwnd);
                if (string.IsNullOrWhiteSpace(tip) && !string.IsNullOrWhiteSpace(exe))
                    tip = GetFriendlyName(exe);
                if (string.IsNullOrWhiteSpace(tip))
                    tip = "Приложение";

                tip = tip.Replace("\r\n", " · ").Replace("\n", " · ").Trim();

                items.Add(new TrayIconDto
                {
                    Hwnd = targetHwnd.ToInt64(),
                    Uid = uID,
                    Callback = uCallback,
                    Version = uVersion,
                    Tooltip = tip,
                    Icon = ExtractIconData(hIcon, exe)
                });
            }
        }
        catch { }
        finally
        {
            if (remoteBuf != IntPtr.Zero)
                VirtualFreeEx(hProc, remoteBuf, 0, MEM_RELEASE);
            CloseHandle(hProc);
        }
    }

    private static string ReadButtonText(
        IntPtr toolbar, IntPtr hProc, IntPtr remoteBuf,
        int idCmd, long iString, byte[] textBuf)
    {
        try
        {
            IntPtr r1 = WinApi.SendMessageTimeout(
                toolbar, TB_GETBUTTONTEXTW, new IntPtr(idCmd), IntPtr.Zero, 2, 100, out IntPtr lenPtr);
            if (r1 != IntPtr.Zero)
            {
                int chars = lenPtr.ToInt32();
                if (chars > 0 && chars < 250)
                {
                    IntPtr r2 = WinApi.SendMessageTimeout(
                        toolbar, TB_GETBUTTONTEXTW, new IntPtr(idCmd), remoteBuf, 2, 100, out _);
                    int bytes = Math.Min((chars + 1) * 2, textBuf.Length);
                    if (r2 != IntPtr.Zero &&
                        ReadProcessMemory(hProc, remoteBuf, textBuf, (nuint)bytes, out _))
                    {
                        string s = Encoding.Unicode.GetString(
                            textBuf, 0, Math.Min(chars * 2, textBuf.Length));
                        int nul = s.IndexOf('\0');
                        return nul >= 0 ? s[..nul] : s;
                    }
                }
            }

            if (iString > 0xFFFF &&
                ReadProcessMemory(hProc, new IntPtr(iString), textBuf, (nuint)textBuf.Length, out nuint rd) &&
                rd >= 2)
            {
                string s = Encoding.Unicode.GetString(textBuf, 0, (int)rd);
                int nul = s.IndexOf('\0');
                if (nul > 0) return s[..nul];
            }
        }
        catch { }
        return string.Empty;
    }

    private static string ExtractIconData(IntPtr hIcon, string? exePath)
    {
        if (hIcon != IntPtr.Zero)
        {
            IntPtr copy = CopyIcon(hIcon);
            if (copy != IntPtr.Zero)
            {
                try
                {
                    using var ico = Icon.FromHandle(copy);
                    using var bmp = ico.ToBitmap();
                    return BitmapToDataUrl(bmp);
                }
                catch { }
                finally { DestroyIcon(copy); }
            }
        }

        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            try
            {
                using var ico = Icon.ExtractAssociatedIcon(exePath);
                if (ico != null)
                {
                    using var bmp = ico.ToBitmap();
                    return BitmapToDataUrl(bmp);
                }
            }
            catch { }
        }
        return string.Empty;
    }

    public static void ClickIcon(
        long hwndVal, uint uid, uint callback, uint version, string button)
    {
        IntPtr hwnd = new(hwndVal);
        if (hwnd == IntPtr.Zero || callback == 0 || !IsWindow(hwnd)) return;

        WinApi.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid != 0) AllowSetForegroundWindow(pid);
        WinApi.SetForegroundWindow(hwnd);

        Point pt = Cursor.Position;
        IntPtr xy = MakeWordPair(pt.X, pt.Y);

        if (version == 4)
        {
            if (button == "right")
            {
                WinApi.PostMessage(hwnd, (int)callback, xy, MakeWordPair(WM_RBUTTONDOWN, (int)uid));
                WinApi.PostMessage(hwnd, (int)callback, xy, MakeWordPair(WM_RBUTTONUP, (int)uid));
                WinApi.PostMessage(hwnd, (int)callback, xy, MakeWordPair(WM_CONTEXTMENU, (int)uid));
            }
            else if (button == "dblclick")
            {
                WinApi.PostMessage(hwnd, (int)callback, xy, MakeWordPair(WM_LBUTTONDBLCLK, (int)uid));
                WinApi.PostMessage(hwnd, (int)callback, xy, MakeWordPair(WM_LBUTTONUP, (int)uid));
            }
            else
            {
                WinApi.PostMessage(hwnd, (int)callback, xy, MakeWordPair(WM_LBUTTONDOWN, (int)uid));
                WinApi.PostMessage(hwnd, (int)callback, xy, MakeWordPair(WM_LBUTTONUP, (int)uid));
                WinApi.PostMessage(hwnd, (int)callback, xy, MakeWordPair(NIN_SELECT, (int)uid));
            }
        }
        else
        {
            IntPtr wp = new((long)uid);
            if (button == "right")
            {
                WinApi.PostMessage(hwnd, (int)callback, wp, new IntPtr(WM_RBUTTONDOWN));
                WinApi.PostMessage(hwnd, (int)callback, wp, new IntPtr(WM_RBUTTONUP));
            }
            else if (button == "dblclick")
            {
                WinApi.PostMessage(hwnd, (int)callback, wp, new IntPtr(WM_LBUTTONDBLCLK));
                WinApi.PostMessage(hwnd, (int)callback, wp, new IntPtr(WM_LBUTTONUP));
            }
            else
            {
                WinApi.PostMessage(hwnd, (int)callback, wp, new IntPtr(WM_LBUTTONDOWN));
                WinApi.PostMessage(hwnd, (int)callback, wp, new IntPtr(WM_LBUTTONUP));
            }
        }
    }

    private static IntPtr MakeWordPair(int lo, int hi)
    {
        uint packed = ((uint)(lo & 0xFFFF)) | (((uint)(hi & 0xFFFF)) << 16);
        return unchecked((IntPtr)(long)packed);
    }

    private static string BitmapToDataUrl(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
    }

    private static string GetFriendlyName(string exePath)
    {
        try
        {
            if (File.Exists(exePath))
            {
                var info = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription))
                    return info.FileDescription.Trim();
                if (!string.IsNullOrWhiteSpace(info.ProductName))
                    return info.ProductName.Trim();
            }
        }
        catch { }
        return Path.GetFileNameWithoutExtension(exePath);
    }
}