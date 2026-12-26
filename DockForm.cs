using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CustomDock;

public sealed class DockForm : Form
{
    private const int HOTKEY_RESTORE_TASKBAR = 1;
    private const int HOTKEY_EXIT = 2;
    private const int HOTKEY_TOGGLE_DOCK = 3;
    private const int BASE_HEIGHT = 128;

    private readonly WebView2 _webView = new();
    private readonly PopupForm _popup = new();
    private readonly StartMenuForm _startMenu = new();
    private readonly WinKeyHook _winKeyHook = new();
    private readonly WindowManager _windowManager = new();
    private readonly System.Windows.Forms.Timer _mouseTimer = new() { Interval = 20 };
    private readonly System.Windows.Forms.Timer _stateTimer = new() { Interval = 450 };
    private readonly System.Windows.Forms.Timer _hideHwndTimer = new() { Interval = 320 };
    private readonly uint _currentPid = (uint)Environment.ProcessId;

    private bool _dockReady;
    private bool _isDockVisible = true;
    private bool _dialogOpen;
    private string _currentTheme = "transparent";
    private string _currentLang = "en";
    private DateTime? _hoverEnterTime;
    private DateTime? _hoverLeaveTime;
    private DateTime _startupGraceUntil = DateTime.UtcNow.AddSeconds(2.5);
    private IntPtr _lastActiveHwnd = IntPtr.Zero;
    private string _lastStateJson = string.Empty;

    private int _dockWidth = 520;

    public DockForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;

        UpdateWindowBounds();

        _webView.Dock = DockStyle.Fill;
        _webView.DefaultBackgroundColor = Color.Transparent;
        Controls.Add(_webView);

        _popup.MessageReceived += OnPopupMessage;
        _popup.PopupClosed += () => SendJson(new { type = "popupClosed" });

        _winKeyHook.WinPressed += () =>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(ToggleStartMenu);
        };

        _mouseTimer.Tick += OnMouseTick;
        _stateTimer.Tick += (_, _) =>
        {
            if (_isDockVisible) PushState(false);
        };
        _hideHwndTimer.Tick += (_, _) =>
        {
            _hideHwndTimer.Stop();
            if (!_isDockVisible && !_popup.IsPopupOpen && !_startMenu.IsMenuOpen)
                WinApi.ShowWindow(Handle, WinApi.SW_HIDE);
        };

        Load += OnLoad;
        FormClosing += OnFormClosing;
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

        uint mods = WinApi.MOD_CONTROL | WinApi.MOD_SHIFT | WinApi.MOD_ALT;
        WinApi.RegisterHotKey(Handle, HOTKEY_RESTORE_TASKBAR, mods, (uint)Keys.T);
        WinApi.RegisterHotKey(Handle, HOTKEY_EXIT, mods, (uint)Keys.Q);
        WinApi.RegisterHotKey(Handle, HOTKEY_TOGGLE_DOCK, mods, (uint)Keys.D);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.Transparent);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WinApi.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == HOTKEY_RESTORE_TASKBAR) WinApi.RestoreTaskbar();
            else if (id == HOTKEY_EXIT) Close();
            else if (id == HOTKEY_TOGGLE_DOCK && _dockReady)
            {
                if (_isDockVisible) HideDock();
                else ShowDock();
            }
        }
        base.WndProc(ref m);
    }

    private async void OnLoad(object? sender, EventArgs e)
    {
        try
        {
            string userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CustomDock", "WebView2");

            var env = await CoreWebView2Environment.CreateAsync(null, userData);
            await _webView.EnsureCoreWebView2Async(env);

            _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;

            string uiPath = Path.Combine(AppContext.BaseDirectory, "ui");
            _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "dock.local", uiPath, CoreWebView2HostResourceAccessKind.Allow);

            _webView.CoreWebView2.WebMessageReceived += OnDockMessage;
            _webView.CoreWebView2.NavigationCompleted += (_, _) =>
            {
                _dockReady = true;
                WinApi.HideTaskbar();
                PushState(true);
                SendVisibility(true);
                _startupGraceUntil = DateTime.UtcNow.AddSeconds(2.5);
                _mouseTimer.Start();
                _stateTimer.Start();
            };

            string ver = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            _webView.CoreWebView2.Navigate($"https://dock.local/index.html?v={ver}");

            await _popup.InitAsync(env, uiPath);
            await _startMenu.InitAsync(env, uiPath);
            _startMenu.SetTheme(_currentTheme);
            _startMenu.SetLang(_currentLang);
            _winKeyHook.Start();
        }
        catch (Exception ex)
        {
            WinApi.RestoreTaskbar();
            MessageBox.Show($"Ошибка запуска WebView2: {ex.Message}", "CustomDock");
            Close();
        }
    }

    private void ToggleStartMenu()
    {
        if (_popup.IsPopupOpen) _popup.ClosePopup(true);
        if (!_startMenu.IsMenuOpen && !_isDockVisible) ShowDock(); _startMenu.Toggle(_dockWidth);
    }

    private void OnMouseTick(object? sender, EventArgs e)
    {
        if (!_dockReady) return;

        IntPtr fg = WinApi.GetForegroundWindow();
        if (fg != IntPtr.Zero && fg != Handle && fg != _popup.Handle && fg != _startMenu.Handle)
        {
            WinApi.GetWindowThreadProcessId(fg, out uint pid);
            if (pid != 0 && pid != _currentPid)
                _lastActiveHwnd = fg;
        }

        WinApi.KeepTaskbarHidden(Handle);

        if (DateTime.UtcNow < _startupGraceUntil || _popup.IsPopupOpen || _startMenu.IsMenuOpen || _dialogOpen)
            return;

        Rectangle screen = GetScreenBounds();
        Point cursor = Cursor.Position;

        int expectedLeft = screen.Left + (screen.Width - _dockWidth) / 2;
        int expectedRight = expectedLeft + _dockWidth;

        bool atBottomEdge = cursor.Y >= screen.Bottom - 7
                            && cursor.X >= screen.Left
                            && cursor.X <= screen.Right;

        bool insideDockArea = cursor.Y >= screen.Bottom - BASE_HEIGHT
                              && cursor.X >= expectedLeft - 24
                              && cursor.X <= expectedRight + 24;

        if (!_isDockVisible)
        {
            if (atBottomEdge && !WinApi.IsFullscreenGameActive())
            {
                _hoverEnterTime ??= DateTime.UtcNow;
                if ((DateTime.UtcNow - _hoverEnterTime.Value).TotalMilliseconds >= 65)
                    ShowDock();
            }
            else _hoverEnterTime = null;
        }
        else
        {
            if (insideDockArea) _hoverLeaveTime = null;
            else
            {
                _hoverLeaveTime ??= DateTime.UtcNow;
                if ((DateTime.UtcNow - _hoverLeaveTime.Value).TotalMilliseconds >= 340)
                    HideDock();
            }
        }
    }

    private void PushState(bool force)
    {
        if (!_dockReady || _webView.CoreWebView2 == null) return;

        var (pinned, running) = _windowManager.BuildSnapshot(_lastActiveHwnd);
        var (level, muted) = AudioHelper.GetState();

        var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        string json = JsonSerializer.Serialize(new
        {
            type = "state", pinned, running, volume = level, muted
        }, opts);

        if (!force && json == _lastStateJson) return;
        _lastStateJson = json;
        _webView.CoreWebView2.PostWebMessageAsJson(json);

        if (_popup.IsPopupOpen && _popup.CurrentKind == "volume")
            _popup.SendJson(new { type = "volumeUpdate", volume = level, muted });
    }

    private void ShowDock()
    {
        _hideHwndTimer.Stop();
        _isDockVisible = true;
        _hoverEnterTime = null;

        UpdateWindowBounds();
        WinApi.ShowWindow(Handle, WinApi.SW_SHOWNOACTIVATE);
        WinApi.SetWindowPos(Handle, WinApi.HWND_TOPMOST, 0, 0, 0, 0,
            WinApi.SWP_NOMOVE | WinApi.SWP_NOSIZE | WinApi.SWP_NOACTIVATE);

        PushState(false);
        SendVisibility(true);
    }

    private void HideDock()
    {
        _popup.ClosePopup(true);
        _isDockVisible = false;
        _hoverLeaveTime = null;
        SendVisibility(false);

        _hideHwndTimer.Stop();
        _hideHwndTimer.Start();
    }

    private void SendVisibility(bool visible) => SendJson(new { type = "visibility", visible });

    private void SendJson(object payload)
    {
        if (_webView.CoreWebView2 == null) return;
        var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(payload, opts));
    }

    private void OnDockMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        HandleMessage(e.WebMessageAsJson);
    }

    private void OnPopupMessage(string json)
    {
        HandleMessage(json);
    }

    private async void HandleMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? type = root.GetProperty("type").GetString();

            switch (type)
            {
                case "syncTheme":
                {
                    string? t = root.GetProperty("theme").GetString();
                    if (!string.IsNullOrWhiteSpace(t))
                    {
                        _currentTheme = t;
                        _startMenu.SetTheme(t);
                    }
                    break;
                }

                case "syncLang":
                {
                    string? l = root.GetProperty("lang").GetString();
                    if (!string.IsNullOrWhiteSpace(l)) { _currentLang = l; _startMenu.SetLang(l); }
                    break;
                }

                case "setLang":
                {
                    string? l = root.GetProperty("lang").GetString();
                    if (!string.IsNullOrWhiteSpace(l))
                    {
                        _currentLang = l;
                        _startMenu.SetLang(l);
                        SendJson(new { type = "setLang", lang = l });
                    }
                    break;
                }

                case "setTheme":
                {
                    string? t = root.GetProperty("theme").GetString();
                    if (!string.IsNullOrWhiteSpace(t))
                    {
                        _currentTheme = t;
                        _startMenu.SetTheme(t);
                        SendJson(new { type = "setTheme", theme = t });
                    }
                    break;
                }

                case "openPopup":
                {
                    string kind = root.GetProperty("kind").GetString() ?? "";
                    int clientX = root.GetProperty("x").GetInt32();

                    if (_popup.IsPopupOpen && _popup.CurrentKind == kind)
                    {
                        _popup.ClosePopup(false);
                        return;
                    }

                    bool justClosedSame = !_popup.IsPopupOpen
                        && _popup.LastClosedKind == kind
                        && (DateTime.UtcNow - _popup.LastClosedUtc).TotalMilliseconds < 280;
                    if (justClosedSame) return;

                    if (_startMenu.IsMenuOpen) _startMenu.CloseMenu(true);

                    int anchorX = Left + clientX;
                    int dockTopY = GetScreenBounds().Bottom - 68;
                    _hideHwndTimer.Stop();

                    if (kind == "windows")
                    {
                        _popup.OpenPopup(kind, anchorX, dockTopY, 260, 422, new
                        {
                            type = "open", kind, theme = _currentTheme
                        });
                    }
                    else if (kind == "volume")
                    {
                        var (lv, mt) = AudioHelper.GetState();
                        _popup.OpenPopup(kind, anchorX, dockTopY, 264, 130, new
                        {
                            type = "open", kind, theme = _currentTheme, volume = lv, muted = mt
                        });
                    }
                    else if (kind == "tray")
                    {
                        var icons = TrayManager.GetTrayIcons();
                        int rows = Math.Clamp((icons.Count + 3) / 4, 1, 4);
                        int h = Math.Max(136, 84 + rows * 50);
                        _popup.OpenPopup(kind, anchorX, dockTopY, 264, h, new
                        {
                            type = "open", kind, theme = _currentTheme, items = icons
                        });
                    }
                    else if (kind == "app")
                    {
                        string name = root.GetProperty("name").GetString() ?? "";
                        string exe = root.GetProperty("exePath").GetString() ?? "";
                        bool pinned = root.GetProperty("pinned").GetBoolean();
                        bool running = root.GetProperty("running").GetBoolean();
                        long hwnd = root.GetProperty("hwnd").GetInt64();
                        int h = running ? 215 : 168;

                        _popup.OpenPopup(kind, anchorX, dockTopY, 254, h, new
                        {
                            type = "open", kind, theme = _currentTheme,
                            item = new { name, exePath = exe, pinned, running, hwnd }
                        });
                    }

                    SendJson(new { type = "popupOpened", kind });
                    break;
                }

                case "refreshTray":
                {
                    if (_popup.IsPopupOpen && _popup.CurrentKind == "tray")
                    {
                        var icons = TrayManager.GetTrayIcons();
                        _popup.SendJson(new { type = "trayUpdate", items = icons });
                    }
                    break;
                }

                case "trayClick":
                {
                    long hwnd = root.GetProperty("hwnd").GetInt64();
                    uint uid = root.GetProperty("uid").GetUInt32();
                    uint cb = root.GetProperty("callback").GetUInt32();
                    uint ver = root.GetProperty("version").GetUInt32();
                    string btn = root.GetProperty("button").GetString() ?? "left";

                    _popup.ClosePopup(true);
                    await Task.Delay(35);
                    TrayManager.ClickIcon(hwnd, uid, cb, ver, btn);
                    break;
                }

                case "activate":
                {
                    _popup.ClosePopup(true);
                    long hwndVal = root.TryGetProperty("hwnd", out var hProp) ? hProp.GetInt64() : 0;
                    string? exe = root.TryGetProperty("exePath", out var pProp) ? pProp.GetString() : null;
                    IntPtr hwnd = new(hwndVal);

                    if (hwnd != IntPtr.Zero && WinApi.IsWindowVisible(hwnd))
                    {
                        if (hwnd == _lastActiveHwnd && !WinApi.IsIconic(hwnd))
                            WinApi.ShowWindow(hwnd, WinApi.SW_MINIMIZE);
                        else
                        {
                            if (WinApi.IsIconic(hwnd)) WinApi.ShowWindow(hwnd, WinApi.SW_RESTORE);
                            WinApi.SetForegroundWindow(hwnd);
                            _lastActiveHwnd = hwnd;
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(exe)) LaunchExe(exe);
                    PushState(true);
                    break;
                }

                case "launch":
                {
                    _popup.ClosePopup(true);
                    string? exe = root.GetProperty("exePath").GetString();
                    if (!string.IsNullOrWhiteSpace(exe)) LaunchExe(exe);
                    break;
                }

                case "closeWindow":
                {
                    _popup.ClosePopup(true);
                    IntPtr hwnd = new(root.GetProperty("hwnd").GetInt64());
                    if (hwnd != IntPtr.Zero)
                        WinApi.PostMessage(hwnd, WinApi.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    await Task.Delay(150);
                    PushState(true);
                    break;
                }

                case "pin":
                {
                    _popup.ClosePopup(true);
                    string? exe = root.GetProperty("exePath").GetString();
                    string? name = root.TryGetProperty("name", out var nProp) ? nProp.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(exe))
                    {
                        _windowManager.PinApp(exe, name);
                        PushState(true);
                    }
                    break;
                }

                case "unpin":
                {
                    _popup.ClosePopup(true);
                    string? exe = root.GetProperty("exePath").GetString();
                    if (!string.IsNullOrWhiteSpace(exe))
                    {
                        _windowManager.UnpinApp(exe);
                        PushState(true);
                    }
                    break;
                }

                case "addPinnedDialog":
                {
                    _popup.ClosePopup(true);
                    _dialogOpen = true;
                    using var dlg = new OpenFileDialog
                    {
                        Title = "Выбери программу для закрепления в доке",
                        Filter = "Программы и ярлыки (*.exe;*.lnk)|*.exe;*.lnk|Все файлы (*.*)|*.*",
                        DereferenceLinks = true
                    };
                    if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.FileName))
                    {
                        _windowManager.PinApp(dlg.FileName);
                        PushState(true);
                    }
                    _dialogOpen = false;
                    break;
                }

                case "startMenu":
                    _popup.ClosePopup(true);
                    await Task.Delay(30);
                    WinApi.OpenStartMenu();
                    break;

                case "power":
                {
                    _popup.ClosePopup(true);
                    string? action = root.GetProperty("action").GetString();
                    if (!string.IsNullOrWhiteSpace(action))
                        WinApi.PowerAction(action);
                    break;
                }

                case "setVolume":
                    AudioHelper.SetVolume(root.GetProperty("value").GetInt32());
                    PushState(true);
                    break;

                case "stepVolume":
                    AudioHelper.StepVolume(root.GetProperty("delta").GetInt32());
                    PushState(true);
                    break;

                case "toggleMute":
                    AudioHelper.ToggleMute();
                    PushState(true);
                    break;

                case "resize":
                {
                    int w = root.GetProperty("width").GetInt32();
                    Rectangle screen = GetScreenBounds();
                    int clamped = Math.Clamp(w, 380, screen.Width - 20);
                    if (clamped != _dockWidth)
                    {
                        _dockWidth = clamped;
                        if (_isDockVisible) UpdateWindowBounds();
                    }
                    break;
                }

                case "exit":
                    Close();
                    break;
            }
        }
        catch { }
    }

    private static void LaunchExe(string exePath)
    {
        try
        {
            Process.Start(new ProcessStartInfo(exePath)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty
            });
        }
        catch { }
    }

    private void UpdateWindowBounds()
    {
        Rectangle screen = GetScreenBounds();
        int left = screen.Left + (screen.Width - _dockWidth) / 2;
        int top = screen.Bottom - BASE_HEIGHT;
        SetBounds(left, top, _dockWidth, BASE_HEIGHT);
    }

    private static Rectangle GetScreenBounds()
        => Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        _mouseTimer.Stop();
        _stateTimer.Stop();
        _hideHwndTimer.Stop();
        _winKeyHook.Dispose();
        _startMenu.Close();
        _popup.Close();
        WinApi.UnregisterHotKey(Handle, HOTKEY_RESTORE_TASKBAR);
        WinApi.UnregisterHotKey(Handle, HOTKEY_EXIT);
        WinApi.UnregisterHotKey(Handle, HOTKEY_TOGGLE_DOCK);
        WinApi.RestoreTaskbar();
    }
}