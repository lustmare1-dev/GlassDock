using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CustomDock;

internal sealed class PopupForm : Form
{
    private readonly WebView2 _webView = new();
    private readonly System.Windows.Forms.Timer _hideTimer = new() { Interval = 190 };

    private bool _ready;
    private DateTime _openedUtc = DateTime.MinValue;

    public bool IsPopupOpen { get; private set; }
    public string CurrentKind { get; private set; } = string.Empty;
    public string LastClosedKind { get; private set; } = string.Empty;
    public DateTime LastClosedUtc { get; private set; } = DateTime.MinValue;

    public event Action<string>? MessageReceived;
    public event Action? PopupClosed;

    public PopupForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        SetBounds(-3000, -3000, 260, 360);

        _webView.Dock = DockStyle.Fill;
        _webView.DefaultBackgroundColor = Color.Transparent;
        Controls.Add(_webView);

        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (!IsPopupOpen)
                WinApi.ShowWindow(Handle, WinApi.SW_HIDE);
        };

        Deactivate += (_, _) =>
        {
            if (IsPopupOpen && (DateTime.UtcNow - _openedUtc).TotalMilliseconds > 180)
                ClosePopup(false);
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
        Show();
        await _webView.EnsureCoreWebView2Async(env);
        _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
        _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
            "dock.local", uiPath, CoreWebView2HostResourceAccessKind.Allow);

        _webView.CoreWebView2.WebMessageReceived += (_, e) =>
        {
            MessageReceived?.Invoke(e.WebMessageAsJson);
        };

        _webView.CoreWebView2.NavigationCompleted += (_, _) =>
        {
            _ready = true;
            if (!IsPopupOpen)
                WinApi.ShowWindow(Handle, WinApi.SW_HIDE);
        };

        string ver = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
        _webView.CoreWebView2.Navigate($"https://dock.local/popup.html?v={ver}");
    }

    public void OpenPopup(
        string kind, int anchorScreenX, int dockTopY,
        int width, int height, object payload)
    {
        if (!_ready || _webView.CoreWebView2 == null) return;

        _hideTimer.Stop();
        IsPopupOpen = true;
        CurrentKind = kind;
        _openedUtc = DateTime.UtcNow;

        Rectangle screen = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        int left = Math.Clamp(anchorScreenX - width / 2, screen.Left + 6, screen.Right - width - 6);
        int top = Math.Max(screen.Top + 6, dockTopY - height);

        SetBounds(left, top, width, height);
        WinApi.ShowWindow(Handle, WinApi.SW_SHOW);
        WinApi.SetWindowPos(Handle, WinApi.HWND_TOPMOST, 0, 0, 0, 0,
            WinApi.SWP_NOMOVE | WinApi.SWP_NOSIZE);
        WinApi.SetForegroundWindow(Handle);

        SendJson(payload);
    }

    public void ClosePopup(bool instant = false)
    {
        if (!IsPopupOpen) return;

        LastClosedKind = CurrentKind;
        LastClosedUtc = DateTime.UtcNow;
        IsPopupOpen = false;
        CurrentKind = string.Empty;

        SendJson(new { type = "close" });

        if (instant)
        {
            _hideTimer.Stop();
            WinApi.ShowWindow(Handle, WinApi.SW_HIDE);
        }
        else
        {
            _hideTimer.Stop();
            _hideTimer.Start();
        }

        PopupClosed?.Invoke();
    }

    public void SendJson(object payload)
    {
        if (!_ready || _webView.CoreWebView2 == null) return;
        var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(payload, opts));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _hideTimer.Stop();
        base.OnFormClosing(e);
    }
}