using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CustomDock;

internal sealed class StartMenuForm : Form
{
    private const int MENU_WIDTH = 396;
    private const int MENU_HEIGHT = 590;

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    private readonly WebView2 _webView = new();
    private readonly System.Windows.Forms.Timer _hideTimer = new() { Interval = 210 };

    private bool _ready;
    private string _theme = "transparent";
    private string _lang = "en";
    private StartMenuDataDto? _cachedData;
    private DateTime _openedUtc = DateTime.MinValue;

    public bool IsMenuOpen { get; private set; }

    public StartMenuForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        SetBounds(-4000, -4000, MENU_WIDTH, MENU_HEIGHT);

        _webView.Dock = DockStyle.Fill;
        _webView.DefaultBackgroundColor = Color.Transparent;
        Controls.Add(_webView);

        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (!IsMenuOpen) WinApi.ShowWindow(Handle, WinApi.SW_HIDE);
        };

        Deactivate += (_, _) =>
        {
            if (IsMenuOpen && (DateTime.UtcNow - _openedUtc).TotalMilliseconds > 220)
                CloseMenu(false);
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WinApi.WS_EX_TOOLWINDOW | WinApi.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WinApi.EnableTransparency(Handle);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.Transparent);
    }

    public async Task InitAsync(CoreWebView2Environment env, string uiPath)
    {
        _ = Task.Run(() => _cachedData = StartAppsScanner.Scan());

        Show();
        await _webView.EnsureCoreWebView2Async(env);
        _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
        _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
            "dock.local", uiPath, CoreWebView2HostResourceAccessKind.Allow);

        _webView.CoreWebView2.WebMessageReceived += OnWebMessage;
        _webView.CoreWebView2.NavigationCompleted += (_, _) =>
        {
            _ready = true;
            if (!IsMenuOpen) WinApi.ShowWindow(Handle, WinApi.SW_HIDE);
        };

        string ver = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
        _webView.CoreWebView2.Navigate($"https://dock.local/start.html?v={ver}");
    }

    public void SetTheme(string theme)
    {
        _theme = theme;
        if (_ready) SendJson(new { type = "setTheme", theme });
    }

    public void SetLang(string lang)
    {
        _lang = lang == "ru" ? "ru" : "en";
        if (_ready) SendJson(new { type = "setLang", lang = _lang });
    }

    public async void Toggle(int dockWindowWidth)
    {
        if (!_ready) return;
        if (IsMenuOpen) { CloseMenu(false); return; }

        _cachedData ??= await Task.Run(StartAppsScanner.Scan);

        _hideTimer.Stop();
        IsMenuOpen = true;
        _openedUtc = DateTime.UtcNow;

        Rectangle screen = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        int h = Math.Min(MENU_HEIGHT, screen.Height - 36);
        int visualDockLeft = screen.Left + (screen.Width - dockWindowWidth) / 2 + 70;
        int desiredLeft = visualDockLeft - MENU_WIDTH + 2;

        int left = desiredLeft >= screen.Left + 2 ? desiredLeft : screen.Left + 2;
        int bottomOffset = desiredLeft >= screen.Left + 2 ? 2 : 74;
        int top = Math.Max(screen.Top + 10, screen.Bottom - h - bottomOffset);

        SetBounds(left, top, MENU_WIDTH, h);
        WinApi.ShowWindow(Handle, WinApi.SW_SHOW);
        WinApi.SetWindowPos(Handle, WinApi.HWND_TOPMOST, 0, 0, 0, 0,
            WinApi.SWP_NOMOVE | WinApi.SWP_NOSIZE);
        ForceForeground();

        SendJson(new { type = "open", theme = _theme, lang = _lang, data = _cachedData });
    }

    public void CloseMenu(bool instant = false)
    {
        if (!IsMenuOpen) return;
        IsMenuOpen = false;
        SendJson(new { type = "close" });

        _hideTimer.Stop();
        if (instant) WinApi.ShowWindow(Handle, WinApi.SW_HIDE);
        else _hideTimer.Start();
    }

    private void ForceForeground()
    {
        IntPtr fg = WinApi.GetForegroundWindow();
        uint curTid = GetCurrentThreadId();
        uint fgTid = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;

        if (fgTid != 0 && fgTid != curTid)
        {
            AttachThreadInput(curTid, fgTid, true);
            WinApi.SetForegroundWindow(Handle);
            AttachThreadInput(curTid, fgTid, false);
        }
        else WinApi.SetForegroundWindow(Handle);
    }

    private void SendJson(object payload)
    {
        if (!_ready || _webView.CoreWebView2 == null) return;
        var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(payload, opts));
    }

    private async void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            string? type = root.GetProperty("type").GetString();

            switch (type)
            {
                case "close":
                    CloseMenu(false);
                    break;

                case "launch":
                {
                    string? path = root.GetProperty("path").GetString();
                    CloseMenu(true);
                    if (!string.IsNullOrWhiteSpace(path))
                        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                    break;
                }

                case "openLocation":
                {
                    string? path = root.GetProperty("path").GetString();
                    CloseMenu(true);
                    if (!string.IsNullOrWhiteSpace(path))
                        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
                        {
                            UseShellExecute = true
                        });
                    break;
                }

                case "rail":
                    CloseMenu(true);
                    OpenRailTarget(root.GetProperty("target").GetString());
                    break;

                case "power":
                {
                    string? action = root.GetProperty("action").GetString();
                    CloseMenu(true);
                    if (!string.IsNullOrWhiteSpace(action))
                        WinApi.PowerAction(action);
                    break;
                }

                case "refresh":
                    _cachedData = await Task.Run(StartAppsScanner.Scan);
                    SendJson(new { type = "data", data = _cachedData });
                    break;
            }
        }
        catch { }
    }

    private static void OpenRailTarget(string? target)
    {
        string? launch = target switch
        {
            "account" => "ms-settings:yourinfo",
            "documents" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "pictures" => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "settings" => "ms-settings:",
            _ => null
        };

        if (!string.IsNullOrWhiteSpace(launch))
        {
            try { Process.Start(new ProcessStartInfo(launch) { UseShellExecute = true }); }
            catch { }
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _hideTimer.Stop();
        base.OnFormClosing(e);
    }
}