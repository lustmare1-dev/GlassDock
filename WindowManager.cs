using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text.Json;
using Microsoft.Win32;

namespace CustomDock;

internal sealed class PinnedApp
{
    public string Name { get; set; } = string.Empty;
    public string ExePath { get; set; } = string.Empty;
}

internal sealed class DockItemDto
{
    public string Name { get; set; } = string.Empty;
    public string ExePath { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public bool Pinned { get; set; }
    public bool Running { get; set; }
    public bool Active { get; set; }
    public long Hwnd { get; set; }
}

internal sealed class WindowManager
{
    private readonly string _pinnedFile;
    private readonly List<PinnedApp> _pinned = new();
    private readonly Dictionary<string, string> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly uint _currentPid = (uint)Environment.ProcessId;

    public WindowManager()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CustomDock");
        Directory.CreateDirectory(dir);
        _pinnedFile = Path.Combine(dir, "pinned.json");
        LoadPinned();
    }

    private void LoadPinned()
    {
        _pinned.Clear();
        if (File.Exists(_pinnedFile))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<List<PinnedApp>>(File.ReadAllText(_pinnedFile));
                if (loaded is { Count: > 0 })
                {
                    _pinned.AddRange(loaded);
                    return;
                }
            }
            catch { }
        }

        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        _pinned.Add(new PinnedApp { Name = "Проводник", ExePath = Path.Combine(winDir, "explorer.exe") });

        string? browser = DetectDefaultBrowser();
        if (!string.IsNullOrWhiteSpace(browser) && File.Exists(browser))
        {
            string bName = GetFriendlyName(browser);
            _pinned.Add(new PinnedApp { Name = bName, ExePath = browser });
        }

        string cmdPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        _pinned.Add(new PinnedApp { Name = "Терминал", ExePath = cmdPath });
        SavePinned();
    }

    private void SavePinned()
    {
        try
        {
            var opts = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(_pinnedFile, JsonSerializer.Serialize(_pinned, opts));
        }
        catch { }
    }

    public void PinApp(string exePath, string? name = null)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return;
        if (_pinned.Any(p => PathsEqual(p.ExePath, exePath))) return;

        _pinned.Add(new PinnedApp
        {
            Name = string.IsNullOrWhiteSpace(name) ? GetFriendlyName(exePath) : name,
            ExePath = exePath
        });
        SavePinned();
    }

    public void UnpinApp(string exePath)
    {
        int removed = _pinned.RemoveAll(p => PathsEqual(p.ExePath, exePath));
        if (removed > 0) SavePinned();
    }

    public (List<DockItemDto> Pinned, List<DockItemDto> Running) BuildSnapshot(IntPtr activeHwnd)
    {
        var openWindows = EnumerateOpenWindows();

        var grouped = new Dictionary<string, List<(IntPtr Hwnd, string Title, string ExePath)>>(StringComparer.OrdinalIgnoreCase);
        var groupOrder = new List<string>();

        foreach (var w in openWindows)
        {
            string key = NormalizePath(w.ExePath);
            if (!grouped.TryGetValue(key, out var list))
            {
                list = new();
                grouped[key] = list;
                groupOrder.Add(key);
            }
            list.Add(w);
        }

        var pinnedDtos = new List<DockItemDto>();
        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pin in _pinned)
        {
            string key = NormalizePath(pin.ExePath);
            usedKeys.Add(key);

            grouped.TryGetValue(key, out var instances);
            bool running = instances is { Count: > 0 };
            IntPtr chosenHwnd = IntPtr.Zero;
            bool isActive = false;

            if (running)
            {
                var activeInst = instances!.FirstOrDefault(x => x.Hwnd == activeHwnd);
                if (activeInst.Hwnd != IntPtr.Zero)
                {
                    chosenHwnd = activeInst.Hwnd;
                    isActive = true;
                }
                else
                {
                    chosenHwnd = instances![0].Hwnd;
                }
            }

            pinnedDtos.Add(new DockItemDto
            {
                Name = pin.Name,
                ExePath = pin.ExePath,
                Icon = GetIconBase64(pin.ExePath, chosenHwnd),
                Pinned = true,
                Running = running,
                Active = isActive,
                Hwnd = chosenHwnd.ToInt64()
            });
        }

        var runningDtos = new List<DockItemDto>();
        foreach (string key in groupOrder)
        {
            if (usedKeys.Contains(key)) continue;
            var instances = grouped[key];
            var activeInst = instances.FirstOrDefault(x => x.Hwnd == activeHwnd);
            var primary = activeInst.Hwnd != IntPtr.Zero ? activeInst : instances[0];

            runningDtos.Add(new DockItemDto
            {
                Name = GetFriendlyName(primary.ExePath, primary.Title),
                ExePath = primary.ExePath,
                Icon = GetIconBase64(primary.ExePath, primary.Hwnd),
                Pinned = false,
                Running = true,
                Active = primary.Hwnd == activeHwnd,
                Hwnd = primary.Hwnd.ToInt64()
            });
        }

        return (pinnedDtos, runningDtos);
    }

    private List<(IntPtr Hwnd, string Title, string ExePath)> EnumerateOpenWindows()
    {
        var result = new List<(IntPtr, string, string)>();

        WinApi.EnumWindows((hwnd, _) =>
        {
            if (!WinApi.IsWindowVisible(hwnd)) return true;

            WinApi.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == _currentPid) return true;

            long exStyle = WinApi.GetWindowLongPtr(hwnd, WinApi.GWL_EXSTYLE);
            bool isTool = (exStyle & WinApi.WS_EX_TOOLWINDOW) != 0;
            bool isApp = (exStyle & WinApi.WS_EX_APPWINDOW) != 0;
            if (isTool && !isApp) return true;

            if (WinApi.GetWindow(hwnd, WinApi.GW_OWNER) != IntPtr.Zero && !isApp)
                return true;

            if (WinApi.DwmGetWindowAttribute(hwnd, WinApi.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            string title = WinApi.GetWindowTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title)) return true;

            string cls = WinApi.GetWindowClass(hwnd);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                or "Windows.UI.Core.CoreWindow")
                return true;

            string? exe = WinApi.GetProcessExePath(hwnd);
            if (string.IsNullOrWhiteSpace(exe)) return true;

            string exeName = Path.GetFileName(exe);
            if (exeName.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && cls != "CabinetWClass")
                return true;

            if (exeName.Equals("TextInputHost.exe", StringComparison.OrdinalIgnoreCase)
                || exeName.Equals("SearchApp.exe", StringComparison.OrdinalIgnoreCase)
                || exeName.Equals("StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase))
                return true;

            result.Add((hwnd, title, exe));
            return true;
        }, IntPtr.Zero);

        return result;
    }

    private string GetIconBase64(string exePath, IntPtr hwnd)
    {
        string key = NormalizePath(exePath);
        if (_iconCache.TryGetValue(key, out string? cached))
            return cached;

        string encoded = string.Empty;

        try
        {
            IntPtr hIcon = IntPtr.Zero;
            if (hwnd != IntPtr.Zero)
            {
                WinApi.SendMessageTimeout(hwnd, WinApi.WM_GETICON, new IntPtr(WinApi.ICON_BIG), IntPtr.Zero, 2, 60, out hIcon);
                if (hIcon == IntPtr.Zero)
                    WinApi.SendMessageTimeout(hwnd, WinApi.WM_GETICON, new IntPtr(WinApi.ICON_SMALL2), IntPtr.Zero, 2, 60, out hIcon);
                if (hIcon == IntPtr.Zero)
                    hIcon = WinApi.GetClassLongPtr(hwnd, WinApi.GCLP_HICON);
                if (hIcon == IntPtr.Zero)
                    hIcon = WinApi.GetClassLongPtr(hwnd, WinApi.GCLP_HICONSM);
            }

            if (hIcon != IntPtr.Zero)
            {
                using var ico = Icon.FromHandle(hIcon);
                using var bmp = ico.ToBitmap();
                encoded = BitmapToDataUrl(bmp);
            }
            else if (File.Exists(exePath))
            {
                using var ico = Icon.ExtractAssociatedIcon(exePath);
                if (ico != null)
                {
                    using var bmp = ico.ToBitmap();
                    encoded = BitmapToDataUrl(bmp);
                }
            }
        }
        catch { }

        if (!string.IsNullOrEmpty(encoded))
            _iconCache[key] = encoded;

        return encoded;
    }

    private static string BitmapToDataUrl(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
    }

    private static string? DetectDefaultBrowser()
    {
        try
        {
            using var userChoice = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
            string? progId = userChoice?.GetValue("ProgId") as string;
            if (string.IsNullOrWhiteSpace(progId)) return null;

            using var cmdKey = Registry.ClassesRoot.OpenSubKey($@"{progId}\shell\open\command");
            string? raw = cmdKey?.GetValue(null) as string;
            if (string.IsNullOrWhiteSpace(raw)) return null;

            raw = raw.Trim();
            if (raw.StartsWith('"'))
            {
                int end = raw.IndexOf('"', 1);
                if (end > 1) return raw.Substring(1, end - 1);
            }
            else
            {
                int space = raw.IndexOf(' ');
                return space > 0 ? raw[..space] : raw;
            }
        }
        catch { }
        return null;
    }

    private static string GetFriendlyName(string exePath, string? fallbackTitle = null)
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

        if (!string.IsNullOrWhiteSpace(fallbackTitle))
            return fallbackTitle;

        return Path.GetFileNameWithoutExtension(exePath);
    }

    private static string NormalizePath(string p)
        => Path.GetFullPath(p).TrimEnd('\\').ToLowerInvariant();

    private static bool PathsEqual(string a, string b)
    {
        try { return NormalizePath(a) == NormalizePath(b); }
        catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}